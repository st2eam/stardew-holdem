using System.Globalization;

namespace StardewHoldem.Core;

// Host-only hints travel with the decision so a stale or cancelled task cannot affect another turn.
internal enum ReadStrength { Ordinary, Strong, Light, Draw }
internal readonly record struct BotChoice(Move Move, long To, ReadStrength Strength);

// Port of the local mockSeat.ts policy. No engine handle, shuffle state or game objects.
public sealed class Strategy
{
    private readonly Dictionary<string,Profile> memory = new();
    private int learned;
    private static readonly Profile Neutral = new();
    private Profile Read(string id) => memory.GetValueOrDefault(id,Neutral);

    internal Strategy Snapshot()
    {
        var next = new Strategy();
        foreach (var item in memory) next.memory.Add(item.Key,item.Value);
        return next;
    }

    public void Observe(TableView v)
    {
        if (v.Phase != Street.Result || v.Hand <= learned) return;
        learned = v.Hand;
        var line = Observation.Line(v,v.Board.Select(EngineRandom.ConvertSuit).ToArray());
        foreach (var group in line.GroupBy(x => x.Action.Index))
        {
            // A timeout must not teach the table that a disconnected human plays tightly.
            if (group.Any(x => x.Action.Temporary)) continue;
            var seat = v.Players[group.Key];
            memory[seat.Id] = Read(seat.Id).Learn(group.ToArray(),seat.Folded ? Array.Empty<int>() : seat.Hole);
        }
    }

    internal double Adjustment(string id,string metric,double prior) => Read(id).Shift(metric,prior);

    private static double Mix(TableView v,PlayerView hero)
    {
        var parts = new List<string> { hero.Id,v.Phase.ToString().ToLowerInvariant() };
        foreach (int c in hero.Hole.Concat(v.Board)) parts.Add($"{ "23456789TJQKA"[c%13]}{"shdc"[c/13]}");
        if (v.Hand != 0)
        {
            parts.Add(v.Hand.ToString(CultureInfo.InvariantCulture));
            parts.Add(v.Current.ToString(CultureInfo.InvariantCulture));
        }
        uint hash = 2166136261;
        foreach (char c in string.Join("|",parts)) hash = unchecked((hash ^ c) * 16777619);
        return hash / 4294967296.0;
    }

    private readonly record struct Style(double Mix, double Size, double Margin);
    private static Style Personality(string name) => name switch
    {
        "Sam" => new(.035,.09,-.012), "Sebastian" => new(.012,.04,-.005),
        "Abigail" => new(.045,.12,-.015), "Shane" => new(.055,.15,-.018),
        "Pam" => new(-.016,-.04,.008), "Harvey" => new(-.055,-.12,.018),
        "Gus" => new(-.008,-.025,.004), "Lewis" => new(-.03,-.07,.012),
        _ => default
    };

    public (Move Move,long To) Decide(TableView v,CancellationToken cancel = default) =>
        Compute(v,cancel,out _);

    internal BotChoice Choose(TableView v,CancellationToken cancel = default)
    {
        var action = Compute(v,cancel,out var strength);
        return new(action.Move,action.To,strength);
    }

    private (Move Move,long To) Compute(TableView v,CancellationToken cancel,out ReadStrength strength)
    {
        strength = ReadStrength.Ordinary;
        cancel.ThrowIfCancellationRequested();
        var hero = v.Players[v.Actor];
        if (hero.Hole.Length != 2 || v.Legal.Max <= 0) throw new ArgumentException("Missing private decision view");
        var style = hero.Id.StartsWith("n:",StringComparison.Ordinal) ? Personality(hero.Name) : default;
        var rivals = v.Players.Where(p => !p.Folded && p != hero).ToArray();
        long current = v.Current, call = v.Legal.Call, bb = v.Blind;
        long effective = Math.Min(v.Legal.Max,rivals.Max(s => s.Stack+s.Bet));
        long min = Math.Min(v.Legal.Max,v.Legal.Min);
        bool canRaise = v.Legal.CanRaise && effective > current;
        (Move,long) Passive(bool stay) => (call == 0 ? Move.Check : stay ? Move.Call : Move.Fold,0);
        static long Round(double x) => (long)Math.Floor(x + .5);
        (Move,long) Raise(double to)
        {
            if (!canRaise) return Passive(true);
            long amount = Math.Max(min,Math.Min(effective,Round(to)));
            return (current == 0 ? Move.Bet : Move.Raise,amount);
        }

        double mix = Math.Clamp(Mix(v,hero)-style.Mix,0,1);
        string pos = Ranges.Position(v,v.Actor);
        int count = v.Players.Length;
        bool inPosition = Enumerable.Range(1,count).Select(i => v.Players[(i+v.Button)%count])
            .Last(p => !p.Folded && !p.AllIn) == hero;
        bool hu = rivals.Length == 1, pre = v.Board.Length == 0;
        int a = hero.Hole[0], b = hero.Hole[1];
        int hi = Math.Max(Cards.Rank(a),Cards.Rank(b)), lo = Math.Min(Cards.Rank(a),Cards.Rank(b));
        bool pair = hi == lo, suited = a/13 == b/13;
        double depth = (double)effective / bb;
        bool premium = pair && hi >= 12 || hi == 14 && lo == 13;
        strength = premium ? ReadStrength.Strong : ReadStrength.Ordinary;
        double pressure = rivals.Average(s => Read(s.Id).Shift("foldRaise",.61));
        if (pre && current <= bb && canRaise)
        {
            int limpers = rivals.Count(s => s.Bet == bb && s != v.Players[v.Big]);
            bool late = pos is "BTN" or "CO" or "SB";
            bool steal = late && limpers == 0 && pressure > .035 && (suited || hi >= 11) && mix < pressure*3;
            bool marginal = !pair && hi < 14 && lo < 10 && (!suited || hi-lo > 3);
            bool tight = marginal && (limpers >= 2 || depth < 27 && count >= 4 || pressure < -.12);
            char entry = OpeningChart.Entry(pos,hi,lo,suited);
            bool open = pair && (depth < 14 || hi >= 9) || depth <= 12 && (hi == 14 || hi >= 12 && lo >= 9)
                || count == 2 && pos == "BTN" && (suited || hi >= 11 || lo >= 6)
                || entry == 'R' || entry == 'M' && mix < .5;
            if (steal || !tight && open)
            {
                if (steal && !open) strength = ReadStrength.Light;
                double size = (pos is "SB" or "BB" ? 3.5 : depth < 35 ? 2 : 2.5) + limpers;
                return Raise(depth <= 10 ? effective : (size + style.Size)*bb);
            }
            return Passive(pos == "SB" && limpers > 0 && suited || pos == "BTN" && hu && lo >= 4 && mix < .55);
        }

        int[] board = v.Board.Select(EngineRandom.ConvertSuit).ToArray();
        int[] hole = hero.Hole.Select(EngineRandom.ConvertSuit).ToArray();
        var line = Observation.Line(v,board);
        var street = line.Where(x => x.Action.Street == v.Phase).ToArray();
        var raises = street.Where(x => x.Action.FullRaise).ToArray();
        var last = raises.LastOrDefault();
        int stage = raises.Length > 0 ? raises.Length : current > bb ? current >= 8*bb ? 2 : 1 : 0;
        int callers = street.Reverse().TakeWhile(x => !x.Action.FullRaise).Count(x => x.Action.Called);
        if (pre)
        {
            string opener = last == null ? "" : Ranges.Position(v,last.Action.Index);
            bool steal = opener is "BTN" or "SB" or "CO";
            bool wide = last != null && Read(v.Players[last.Action.Index].Id).Shift("pfr",.2) > .065;
            bool squeeze = stage == 1 && callers > 0;
            bool lightThree = suited && hi == 14 && lo <= 5 && stage == 1 && current <= 4*bb &&
                depth >= 50 && mix < (squeeze ? .24 : .12) + pressure;
            bool strong = premium || stage == 1 && (pair && hi >= (steal || wide ? 9 : 11)
                || hi == 14 && lo == 12 && (suited || steal || wide));
            if (pair && hi >= 13 && stage >= 2) return Raise(effective);
            if (canRaise && (strong || lightThree) && (stage == 1 || premium && stage == 2 && current <= 14*bb))
            {
                strength = strong ? ReadStrength.Strong : ReadStrength.Light;
                double factor = stage == 2 ? inPosition ? 2.25 : 2.6 : (inPosition ? 3.1 : 3.9) + callers;
                double size = current * (factor + style.Size);
                return Raise(size >= .35*effective ? effective : size);
            }
            if (!pair && !suited && lo < 9 && hi < 14 && call >= 2*bb && count > 2 && call > v.Total*.16)
                return Passive(false);
        }

        var profiles = v.Players.Select(s => Read(s.Id)).ToArray();
        var r = new Ranges(v,board,hole,line,profiles);
        string seed = FormattableString.Invariant($"{hero.Id}-{v.Hand}-{current}-") + string.Join("-",board.Concat(hole));
        long Target(double fraction)
        {
            long to = current + Round((v.Total+call)*fraction);
            return Math.Max(min,Math.Min(effective,to >= effective*.83 ? effective : to));
        }
        double[] sizes = style.Size == 0 ? new[] { .34,.72,1.16 } :
            new[] { Math.Max(.25,.34+style.Size),.72+style.Size,1.16+style.Size, style.Size >= .09 ? 2 : 1.5 };
        long[] targets = canRaise && !pre ? sizes.Select(Target).Distinct().ToArray() : Array.Empty<long>();
        var ev = Value.Evaluate(v,board,hole,r,targets,inPosition,seed,cancel);
        double pot = ev.Pot, equity = ev.Equity, price = call/Math.Max(1,pot);
        double spr = Math.Max(0,effective-current)/Math.Max(1,pot);
        if (pre)
        {
            if (pair && hi >= 13) return Raise(effective);
            bool playable = pair || suited || lo >= 10;
            double margin = (inPosition ? .035 : .08) + (playable ? 0 : .1) +
                (stage >= 2 && !premium ? .05 : 0) + (rivals.Length > 2 && !pair ? .03 : 0) + style.Margin;
            bool setMine = pair && depth >= 18.0*call/bb && price <= .34;
            return Passive(setMine || equity >= price + (spr == 0 ? 0 : margin));
        }

        // Capture only the acting bot's current estimate. Never re-evaluate after the next street is dealt.
        strength = equity >= (hu ? .59 : .54) ? ReadStrength.Strong :
            r.Draw && board.Length < 5 ? ReadStrength.Draw :
            equity < .37 ? ReadStrength.Light : ReadStrength.Ordinary;
        var best = ev.Candidates.MaxBy(c => c.Ev);
        double edge = best == null ? double.NegativeInfinity : (best.Ev-Math.Max(0,ev.Passive))/pot;
        bool value = equity >= (call > 0 ? .79 : hu ? .59 : .54);
        bool trap = hu && call == 0 && !r.Now.Wet && board.Length < 5 && mix > .92;
        if (best != null && value && !trap && edge > -.025) return Raise(best.To);

        double blocker = Math.Clamp(r.Blocked*.8,-.08,.2) + (hi == 14 ? .045 : 0);
        double leverage = Math.Clamp(r.Advantage+r.Nuts,-.14,.18);
        bool light = call == 0 && hu && equity < .37 && (inPosition || blocker > .08 || hi == 14);
        if (hu && board.Length == 5 && hero.Bet == 0 && (call > 0 || canRaise))
        {
            long wager = call > 0 ? call : best!.To;
            // Reconstruct the bettor's range BEFORE this bet, avoiding a second conditioning.
            var prior = call > 0 && street.LastOrDefault()?.Action.Aggressive == true
                ? new Ranges(v,board,hole,line[..^1],profiles) : r;
            var policy = RiverSolver.Solve(r.Now.Hands,ev.Pot-2*call,Math.Min(wager,effective),
                call > 0 ? prior.Rivals[0].Weights : r.Own.Weights,
                call > 0 ? r.Own.Weights : r.Rivals[0].Weights,cancel);
            int index = Array.FindIndex(r.Now.Hands,h => h.Key == LocalEquity.Key(hole));
            if (call > 0) return Passive(equity >= .5 || ev.Passive >= -pot*.025 &&
                mix < policy.Call[index]+r.Aggression+blocker);
            if (light && mix < Math.Max(Math.Max(blocker,hi == 14 ? .05 : 0),policy.Bet[index]*.54)
                + r.Fold + leverage && edge > -.26) return Raise(wager);
        }
        bool semi = r.Draw && equity > price && mix < (call > 0 ? .14 : .55) + r.Fold + leverage;
        bool bluff = light && mix < .16 + r.Fold*1.6 + blocker+leverage - (r.Now.Wet ? .08 : 0);
        if (best != null && hu && call == 0 && inPosition && r.Fold > .055 && equity < .48 &&
            best.Fold > .48 && edge > 0 && mix < Math.Min(.78,r.Fold*4)) return Raise(best.To);
        if (best != null && hu && (semi || bluff) && spr > .8 && edge > (semi ? -.12 : -.07))
        {
            strength = semi ? ReadStrength.Draw : ReadStrength.Light;
            return Raise(best.To);
        }
        double caution = call > 0 && price > .15 ? (last?.Raises > 0 ? .075 : .025) - r.Aggression*.32 + style.Margin : 0;
        return Passive(ev.Passive >= pot*caution || equity >= .5);
    }
}
