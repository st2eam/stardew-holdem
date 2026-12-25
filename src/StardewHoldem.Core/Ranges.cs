using System.Numerics;

namespace StardewHoldem.Core;

internal sealed class BoardRanks
{
    public readonly Combo[] Hands;
    public readonly double[] Rank = new double[52 * 52];
    public readonly bool[] Draw = new bool[52 * 52];
    public readonly bool Wet;
    public BoardRanks(int[] board)
    {
        Hands = LocalEquity.Combinations(board);
        for (int i = 0; i < Hands.Length;)
        {
            int j = i + 1;
            while (j < Hands.Length && Hands[j].Score == Hands[i].Score) j++;
            double mid = (double)(i+j) / (2 * Hands.Length);
            for (; i < j; i++)
            {
                var h = Hands[i];
                Rank[h.Key] = board.Length == 0 ? h.Prior : mid;
                Draw[h.Key] = h.Draw;
            }
        }
        int mask = 0;
        foreach (int card in board) mask |= 1 << Cards.Rank(card);
        if ((mask & 16384) != 0) mask |= 2;
        int connected = Enumerable.Range(1,10).Max(i => BitOperations.PopCount((uint)(mask & (31 << i))));
        int suited = Enumerable.Range(0,4).Max(i => board.Count(c => c/13 == i));
        Wet = suited >= 3 || connected >= 3 || (suited == 2 && connected >= 2);
    }
}

internal sealed record WeightedSeat(PlayerView Seat, double[] Weights, double Mean, double Nuts,
    double Blocker, double Fold, double Aggression);

internal sealed class Ranges
{
    private static readonly BoardRanks Starting = new(Array.Empty<int>());
    public readonly BoardRanks Now;
    public readonly Combo[] Visible;
    public readonly WeightedSeat Own;
    public readonly WeightedSeat[] Rivals;
    public readonly double Advantage, Nuts, Blocked, Fold, Aggression, Percentile;
    public readonly bool Draw;

    public static string Position(TableView v,int i)
    {
        if (i == v.Button) return "BTN";
        if (i == v.Big) return "BB";
        if (i == v.Small) return "SB";
        int distance = (v.Button - i + v.Players.Length) % v.Players.Length;
        return distance == 1 ? "CO" : distance == 2 ? "HJ" : "UTG";
    }

    public Ranges(TableView v, int[] board, int[] hole, Observation[] line, Profile[] profiles)
    {
        Now = board.Length == 0 ? Starting : new BoardRanks(board);
        var streets = new Dictionary<int,BoardRanks> { [board.Length] = Now };
        Visible = Now.Hands.Where(h => !h.Blocks(hole)).ToArray();
        int count = v.Players.Length;
        WeightedSeat Estimate(int i)
        {
            var seat = v.Players[i];
            var profile = profiles[i];
            string pos = Position(v,i);
            bool late = pos is "BTN" or "SB" or "CO";
            double[] weights = new double[52 * 52];
            double exponent = seat.Bet > v.Blind ? 1.8 : seat.HandBet > v.Blind ? 1 : 0;
            foreach (var h in Now.Hands) weights[h.Key] = line.Length == 0 ? Math.Pow(h.Prior,exponent) : 1;
            foreach (var obs in line.Where(x => x.Action.Index == i))
            {
                var a = obs.Action;
                if (obs.Board.Length == 0)
                {
                    bool raise = a.Aggressive, three = obs.Raises >= 1 && raise;
                    double loose = profile.Shift(three ? "threeBet" : raise ? "pfr" : "vpip", three ? .09 : raise ? .2 : .31);
                    double power = (three ? obs.Raises >= 2 ? 7 : obs.Callers > 0 ? 3.1 : 4 :
                        raise ? count == 2 ? .48 : late ? 1.05 : 1.95 :
                        obs.Raises > 0 ? pos == "BB" ? .65 : 1.25 : .45) *
                        (a.Depth <= 18 ? .72 : 1) * (1 - 2.4 * loose);
                    foreach (var h in Now.Hands)
                    {
                        bool premium = h.Prior > .9, elite = h.A%13 == h.B%13 && h.A%13 >= 10;
                        if (a.Move == Move.Check) weights[h.Key] *= premium ? .28 : 1;
                        else
                        {
                            double cap = !raise && a.CanRaise && premium ? elite ? .14 : .43 : 1;
                            bool narrow = (three || a.To > 10*v.Blind) && !elite && h.Prior < .95;
                            weights[h.Key] *= Math.Max(.0001, Math.Pow(h.Prior,power)*cap*(narrow ? .26 : 1));
                        }
                    }
                    continue;
                }
                // The rank of an earlier draw must not depend on later cards.
                if (!streets.TryGetValue(obs.Board.Length,out var ranks))
                    streets[obs.Board.Length] = ranks = new BoardRanks(obs.Board);
                double bluff = profile.Shift("aggression",.31) + profile.Shown(obs);
                double tendency = -profile.Shift("foldBet",.44);
                double pressure = Math.Min(1.5,a.Size) + (obs.Raises > 0 ? .6 : 0);
                foreach (var h in Now.Hands)
                {
                    int k = h.Key;
                    double q = ranks.Rank[k], high = q*q*q*q, draw = ranks.Draw[k] ? .52 : 0;
                    weights[k] *= a.Move == Move.Check ? 1 - .6*high :
                        a.Called ? Math.Max(.045,.09 + tendency + q*q + draw - (a.CanRaise ? .62*high*high : 0)
                            - .24*a.Price/a.Before) :
                        Math.Max(.018,(.105 + bluff*.76)/(1+pressure) + draw +
                            2.6*high*(1 - Math.Min(.94,pressure*.65)*(1-high)));
                }
            }
            double sum = 0, mean = 0, nuts = 0, blocked = 0, removed = 0;
            foreach (var h in Now.Hands)
            {
                double w = weights[h.Key], rank = Now.Rank[h.Key];
                sum += w;
                mean += w * rank;
                if (rank >= .965) nuts += w;
                if (!h.Blocks(hole)) continue;
                removed += w;
                if (rank >= .965) blocked += w;
            }
            return new(seat,weights,mean/sum,nuts/sum,(nuts > 0 ? blocked/nuts : 0) - removed/sum,
                profile.Shift("foldBet",.44),profile.Shift("aggression",.31));
        }
        Own = Estimate(v.Actor);
        Rivals = Enumerable.Range(0,count).Where(i => i != v.Actor && !v.Players[i].Folded).Select(Estimate).ToArray();
        Advantage = Own.Mean - Rivals.Average(r => r.Mean);
        Nuts = Own.Nuts - Rivals.Average(r => r.Nuts);
        Blocked = Rivals.Average(r => r.Blocker);
        Fold = Rivals.Average(r => r.Fold);
        Aggression = Rivals.Average(r => r.Aggression);
        Percentile = Now.Rank[LocalEquity.Key(hole)];
        Draw = LocalEquity.HasDraw(board,hole[0],hole[1]);
    }
}
