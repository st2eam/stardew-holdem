namespace StardewHoldem.Core;

internal readonly record struct Layer(long Cap,long Amount);
internal sealed record Estimate(long To,double Ev,double Fold);
internal sealed record Evaluation(double Equity,double Passive,long Pot,int Samples,Estimate[] Candidates);

internal static class Value
{
    internal static Layer[] Layers(TableView v, long cap, Dictionary<string,long> extra)
    {
        var levels = new SortedSet<long> { cap };
        long[] bets = new long[v.Players.Length];
        for (int i = 0; i < bets.Length; i++)
        {
            var p = v.Players[i];
            long bet = extra.GetValueOrDefault(p.Id);
            bets[i] = i == v.Actor ? cap : Math.Min(cap,p.HandBet + bet);
            if (!p.Folded && (p.AllIn || bet == p.Stack)) levels.Add(bets[i]);
        }
        long prev = 0;
        var layers = new List<Layer>();
        foreach (long level in levels)
        {
            layers.Add(new(level,bets.Sum(x => Math.Max(0,Math.Min(x,level) - prev))));
            prev = level;
        }
        return layers.ToArray();
    }

    internal static double Share(int[] scores, int ours, long[] caps, Layer[] layers)
    {
        double amount = 0;
        foreach (var layer in layers)
        {
            int winners = 1;
            for (int i = 0; i < scores.Length; i++)
            {
                if (caps[i] < layer.Cap || scores[i] < 0) continue;
                if (scores[i] > ours) { winners = 0; break; }
                if (scores[i] == ours) winners++;
            }
            if (winners > 0) amount += (double)layer.Amount / winners;
        }
        return amount;
    }

    private sealed class Candidate
    {
        public readonly long To, Risk, Raise;
        public readonly double Price;
        public readonly long[] Calls, Limits;
        public double Sum, Folds;
        private readonly long cap;
        private readonly Dictionary<int,Layer[]> cache = new();
        public Candidate(TableView v,WeightedSeat[] rivals,long to,long pot)
        {
            var hero = v.Players[v.Actor];
            To = to;
            Risk = to - hero.Bet;
            Raise = Risk - v.Legal.Call;
            Price = (double)Raise / Math.Max(1,pot);
            cap = hero.HandBet + Risk;
            Calls = rivals.Select(r => r.Seat.AllIn ? 0 : Math.Min(r.Seat.Stack,to-r.Seat.Bet)).ToArray();
            Limits = rivals.Select((r,i) => Math.Min(cap,r.Seat.HandBet + Calls[i])).ToArray();
        }

        public Layer[] Outcome(TableView v,WeightedSeat[] rivals,int mask)
        {
            if (cache.TryGetValue(mask,out var layers)) return layers;
            var extra = new Dictionary<string,long>();
            for (int i = 0; i < rivals.Length; i++)
                if ((mask & (1 << i)) != 0) extra[rivals[i].Seat.Id] = Calls[i];
            return cache[mask] = Layers(v,cap,extra);
        }
    }

    public static Evaluation Evaluate(TableView v, int[] board, int[] hole, Ranges r, long[] targets,
        bool inPosition, string seed, CancellationToken cancel)
    {
        var hero = v.Players[v.Actor];
        long call = v.Legal.Call, cap = hero.HandBet + call;
        var layers = Layers(v,cap,new());
        long pot = layers.Sum(l => l.Amount);
        var rivals = r.Rivals;
        var caps = rivals.Select(x => x.Seat.AllIn ? x.Seat.HandBet : cap).ToArray();
        var distributions = rivals.Select(x =>
        {
            double sum = 0;
            return r.Visible.Select(h => sum += x.Weights[h.Key]).ToArray();
        }).ToArray();
        var response = new EngineRandom(seed + "-responses");
        double[] uniform = new double[rivals.Length];
        int[] active = new int[rivals.Length];
        bool future = board.Length is > 0 and < 5;
        long cover = rivals.Where(x => !x.Seat.AllIn).Select(x => x.Seat.Stack + x.Seat.Bet - v.Current).DefaultIfEmpty().Max();
        long behind = Math.Max(0,Math.Min(hero.Stack - call,cover));
        double implied = future && r.Draw ? Math.Min(behind,pot)*(inPosition ? .21 : .13) : 0;
        double reverse = future && !r.Draw && r.Percentile < .88 && call > .1*pot ?
            Math.Min(behind,pot)*((r.Now.Wet ? .055 : .025) + (inPosition ? 0 : .027)) : 0;
        var candidates = targets.Select(to => new Candidate(v,rivals,to,pot)).ToArray();
        double mass = 0, won = 0;
        double Passive() => won/mass - call + implied*won/mass - reverse*(1-won/mass/pot);
        bool Close()
        {
            var values = candidates.Select(x => x.Sum/mass).Append(Passive()).ToList();
            if (call > 0) values.Add(0);
            values.Sort();
            return values.Count >= 2 && values[^1] - values[^2] < pot*.065;
        }
        void Visit(int ours,int[] scores,int[] indices,double w)
        {
            mass += w;
            won += w * Share(scores,ours,caps,layers);
            if (candidates.Length == 0) return;
            // Same rollout and response draws for all potential raise sizes.
            if (rivals.Length > 1)
                for (int i = 0; i < rivals.Length; i++) uniform[i] = response.Next();
            foreach (var c in candidates)
            {
                int mask = 0;
                double fold = 0, reRaise = 0;
                for (int i = 0; i < rivals.Length; i++)
                {
                    var h = r.Visible[indices[i]];
                    double q = r.Now.Rank[h.Key];
                    var rival = rivals[i];
                    double cutoff = .32 + .23*Math.Min(1.5,c.Price) + rival.Fold - (h.Draw ? .31 : 0) - (call > 0 ? .12 : 0);
                    double chance = rival.Seat.AllIn ? 0 : Math.Clamp(.5 + 2.25*(cutoff-q),.01,.975);
                    if (rivals.Length == 1) fold = chance;
                    if (rivals.Length > 1 && uniform[i] < chance) active[i] = -1;
                    else
                    {
                        mask |= 1 << i;
                        active[i] = scores[i];
                        if (rival.Seat.Stack > c.Calls[i] && hero.Stack > c.Risk)
                            reRaise = Math.Max(reRaise,Math.Clamp(.025 + rival.Aggression*.35 + .5*Math.Pow(q,12),0,.7));
                    }
                }
                if (mask == 0) fold = 1;
                double called = Share(active,ours,c.Limits,c.Outcome(v,rivals,mask)) - c.Risk;
                double extra = Math.Max(0,Math.Min(c.Raise*1.7,behind-c.Raise));
                double raised = r.Percentile < .87 && !r.Draw ? -c.Risk : called + (called > 0 ? extra : -extra);
                c.Sum += w * (fold*(pot-call) + (1-fold)*(called + reRaise*(raised-called)));
                c.Folds += w * fold;
            }
        }

        int samples = LocalEquity.Runouts(board,hole,r.Visible,distributions,new EngineRandom(seed),Visit,Close,cancel);
        return new(won/mass/pot,Passive(),pot,samples,candidates.Select(c => new Estimate(c.To,c.Sum/mass,c.Folds/mass)).ToArray());
    }
}
