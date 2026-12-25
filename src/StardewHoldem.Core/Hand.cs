namespace StardewHoldem.Core;

public enum Street { Waiting, Preflop, Flop, Turn, River, Result }
public enum Move { None, Small, Big, Fold, Check, Call, Bet, Raise, AllIn }

public sealed class Seat
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Bot => Id.StartsWith("n:", StringComparison.Ordinal);
    public long Stack { get; set; }
    public Seat() { }
    public Seat(string id, string name, long stack) => (Id, Name, Stack) = (id, name, stack);
}

public sealed record Play(int Index, Street Street, Move Move, long To, long Paid, long Price, long Before,
    bool FullRaise, bool CanRaise, bool Temporary, double Depth)
{
    public bool Aggressive => Paid > Price && Move is Move.Bet or Move.Raise or Move.AllIn;
    public bool Called => Move == Move.Call || (Move == Move.AllIn && !Aggressive);
    public double Size => (double)Math.Max(0, Paid - Price) / Math.Max(1, Before + Price);
}
public sealed record Pot(long Value, int[] Winners, int Category)
{
    // Winners are already clockwise from left of the dealer.
    public long Award(int seat)
    {
        int k = Array.IndexOf(Winners, seat);
        return k < 0 ? 0 : Value / Winners.Length + (k < Value % Winners.Length ? 1 : 0);
    }
}
public sealed record Options(long Call, long Min, long Max, bool CanRaise)
{
    public long Target(long current, long pot, int percent)
    {
        return Fraction(current,pot,percent,100);
    }

    public long Fraction(long current, long pot, int numerator, int denominator)
    {
        if (!CanRaise) return Max;
        long extra = ((pot + Call) * numerator + denominator / 2) / denominator;
        return Math.Clamp(current + extra,Math.Min(Min,Max),Max);
    }
}

public sealed class Hand
{
    public Seat[] Seats { get; }
    public int Button { get; }
    public int Small => Seats.Length == 2 ? Button : Next(Button);
    public int Big => Next(Small);
    public long Blind { get; }
    public Street Phase { get; private set; } = Street.Preflop;
    public int Actor { get; private set; } = -1;
    public long Current { get; private set; }
    public long Increment { get; private set; }
    public long[] Paid { get; }
    public long[] Bets { get; }
    public long[] Refunds { get; }
    public long[] Start { get; }
    public bool[] Folded { get; }
    public List<int> Board { get; } = new();
    public List<Play> History { get; } = new();
    public List<Pot> Pots { get; } = new();
    public int[][] Best { get; }
    public bool Showdown => Phase == Street.Result && Folded.Count(f => !f) > 1;
    public long Total => Phase == Street.Result ? Pots.Sum(p => p.Value) : Paid.Sum();
    private readonly int[][] holes;
    private readonly long[] last;
    private readonly int[] deck;
    private int cursor;

    public Hand(Seat[] seats, int button, long bigBlind, Random rng, int[]? fixedDeck = null)
    {
        int n = seats.Length;
        if (n is < 2 or > 6 || button < 0 || button >= n || bigBlind < 2 || bigBlind % 2 != 0 ||
            seats.Any(p => p.Stack <= 0) || seats.Select(p => p.Id).Distinct().Count() != n)
            throw new ArgumentException("Invalid hand");
        Seats = seats;
        Button = button;
        Blind = Current = Increment = bigBlind;
        Start = seats.Select(s => s.Stack).ToArray();
        Refunds = new long[n];
        last = Enumerable.Repeat(-1L, n).ToArray();
        Paid = new long[n]; Bets = new long[n]; Folded = new bool[n];
        holes = seats.Select(_ => new int[2]).ToArray();
        Best = seats.Select(_ => Array.Empty<int>()).ToArray();
        deck = fixedDeck?.ToArray() ?? Cards.Shuffle(rng);
        if (fixedDeck != null && (deck.Length != 52 || deck.Any(c => c is < 0 or >= 52) || deck.Distinct().Count() != 52))
            throw new ArgumentException("Invalid deck");
        for (int card = 0; card < 2; card++)
        for (int i = 1; i <= n; i++)
            holes[(button + i) % n][card] = deck[cursor++];
        Post(Small, Blind / 2, Move.Small);
        Post(Big, Blind, Move.Big);
        Advance(Big);
    }

    private int Next(int i) => (i + 1) % Seats.Length;
    private bool Live(int i) => !Folded[i] && Seats[i].Stack > 0;
    private IEnumerable<int> Positions => Enumerable.Range(0, Seats.Length);
    private void Post(int i, long amount, Move move)
    {
        long paid = Math.Min(Seats[i].Stack, amount);
        Seats[i].Stack -= paid; Paid[i] += paid; Bets[i] += paid;
        if (move is Move.Small or Move.Big)
            History.Add(new(i, Phase, move, Bets[i], paid, 0, Total - paid, false, false, false, 0));
    }

    public int[] Visible(int i, string viewer) =>
        (viewer == Seats[i].Id || (Showdown && !Folded[i])) ? holes[i].ToArray() : Array.Empty<int>();

    public Options Legal()
    {
        if (Actor < 0) return new(0, 0, 0, false);
        int i = Actor;
        long max = Bets[i] + Seats[i].Stack;
        bool open = last[i] < 0 || Current - last[i] >= Increment;
        return new(Math.Min(Current - Bets[i], Seats[i].Stack), Current + Increment, max,
            open && max > Current && Positions.Any(j => j != i && Live(j) && Bets[j] + Seats[j].Stack > Current));
    }

    public bool Act(string id, Move move, long to = 0, bool temporary = false)
    {
        int i = Actor;
        if (i < 0 || Seats[i].Id != id) return false;
        var legal = Legal();
        long before = Total, prior = Bets[i];
        long cover = Positions.Where(j => j != i && !Folded[j]).Max(j => Bets[j] + Seats[j].Stack);
        double depth = (double)Math.Min(cover, legal.Max) / Blind;
        if (move == Move.AllIn)
        {
            to = legal.Max;
            move = to <= Current ? Move.Call : Current == 0 ? Move.Bet : Move.Raise;
        }
        switch (move)
        {
            case Move.Check when legal.Call == 0:
            case Move.Fold:
                Folded[i] = move == Move.Fold;
                break;
            case Move.Call when legal.Call > 0:
                Post(i, legal.Call, move);
                break;
            case Move.Raise when Current > 0:
            case Move.Bet when Current == 0:
                if (!legal.CanRaise || to <= Current || to > legal.Max || (to < legal.Min && to != legal.Max))
                    return false;
                Increment = Math.Max(Increment, to - Current);
                Current = to;
                Post(i, to - Bets[i], move);
                break;
            default: return false;
        }
        long paid = Bets[i] - prior;
        History.Add(new(i, Phase, paid > 0 && Seats[i].Stack == 0 ? Move.AllIn : move,
            Bets[i], paid, legal.Call, before, (move is Move.Raise or Move.Bet) && to >= legal.Min,
            legal.CanRaise, temporary, depth));
        last[i] = Current;
        Advance(i);
        return true;
    }

    private void Advance(int after)
    {
        while (true)
        {
            if (Folded.Count(f => !f) == 1) { Settle(); return; }
            int live = Positions.Count(Live);
            if (live == 1) Current = Bets.Max();
            for (int k = 1; k <= Seats.Length; k++)
            {
                int i = (after + k) % Seats.Length;
                if (!Live(i)) continue;
                // A sole non-all-in player still owes any outstanding call.
                if (Bets[i] < Current || (live > 1 && last[i] < 0))
                {
                    Actor = i;
                    return;
                }
            }
            if (Phase == Street.River) { Settle(); return; }
            Phase++;
            cursor++; // burn
            int count = Phase == Street.Flop ? 3 : 1;
            for (int i = 0; i < count; i++) Board.Add(deck[cursor++]);
            Current = 0;
            Increment = Blind;
            Array.Clear(Bets);
            Array.Fill(last, -1L);
            after = Button;
        }
    }

    private void Settle()
    {
        Actor = -1;
        Phase = Street.Result;
        var scores = new int[Seats.Length];
        if (Showdown)
        {
            foreach (int i in Positions.Where(i => !Folded[i]))
            {
                Best[i] = new int[5];
                scores[i] = Cards.Best(holes[i].Concat(Board).ToArray(), Best[i]);
            }
        }

        // Folded contributions are dead money, not new side-pot boundaries.
        // Merge equal eligibility before splitting odd units between tied winners.
        var layers = new List<(long Amount, int[] Contenders)>();
        long previous = 0;
        foreach (long level in Paid.Where(x => x > 0).Distinct().OrderBy(x => x))
        {
            var donors = Positions.Where(i => Paid[i] >= level).ToArray();
            long value = (level - previous) * donors.Length;
            previous = level;
            if (donors.Length == 1 && !Folded[donors[0]])
            {
                Refunds[donors[0]] += value;
                Seats[donors[0]].Stack += value; // uncalled
                continue;
            }
            var eligible = donors.Where(i => !Folded[i]).ToArray();
            if (eligible.Length == 0)
                eligible = layers.Count == 0 ? Positions.Where(i => !Folded[i]).ToArray() : layers[^1].Contenders;
            if (layers.Count != 0 && layers[^1].Contenders.SequenceEqual(eligible))
                layers[^1] = (layers[^1].Amount + value, eligible);
            else
                layers.Add((value, eligible));
        }
        foreach (var (value, eligible) in layers)
        {
            int top = eligible.Max(i => scores[i]);
            var winners = eligible.Where(i => scores[i] == top)
                .OrderBy(i => (i + Seats.Length - Button - 1) % Seats.Length).ToArray();
            var pot = new Pot(value, winners, Showdown ? top >> 20 : -1);
            foreach (int i in winners) Seats[i].Stack += pot.Award(i);
            Pots.Add(pot);
        }
        if (Seats.Sum(s => s.Stack) != Start.Sum()) throw new InvalidOperationException("Chip balance");
    }
}
