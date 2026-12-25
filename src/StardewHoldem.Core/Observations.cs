namespace StardewHoldem.Core;

// Reconstruct each decision using only the board and pot visible at that time.
internal sealed record Observation(Play Action, int[] Board, int Raises, int Callers)
{
    public string Bucket => $"show-{Action.Street}-{Action.Size >= .65}";

    public static Observation[] Line(TableView v, int[] board)
    {
        var result = new List<Observation>();
        int raises = 0, callers = 0;
        Street last = Street.Waiting;
        foreach (var p in v.Plays.Skip(2))
        {
            if (p.Street != last) { raises = callers = 0; last = p.Street; }
            int n = last switch { Street.Preflop => 0, Street.Flop => 3, Street.Turn => 4, _ => 5 };
            result.Add(new(p,board[..n],raises,callers));
            if (p.FullRaise) { raises++; callers = 0; }
            if (p.Called) callers++;
        }
        return result.ToArray();
    }
}

internal sealed class Profile
{
    private readonly record struct Rate(int Count, int Hits, double Recent, double Weight);
    private readonly Dictionary<string,Rate> rates = new();
    public double Shift(string metric, double prior)
    {
        if (!rates.TryGetValue(metric,out var r)) return 0;
        double sample = .28 * r.Hits / r.Count + .72 * r.Recent / r.Weight;
        return Math.Clamp((sample - prior) * r.Count / (r.Count + 12), -.24, .24);
    }

    public double Shown(Observation a) => rates.TryGetValue(a.Bucket,out var r)
        ? (r.Recent - .25 * r.Weight) / (r.Weight + 18) * .12 : 0;

    // Copy-on-write: already running jobs retain an immutable prior.
    public Profile Learn(Observation[] line, int[] shown)
    {
        var next = new Profile();
        foreach (var item in rates) next.rates.Add(item.Key,item.Value);
        void Note(string key, bool yes)
        {
            var r = next.rates.GetValueOrDefault(key);
            int hit = yes ? 1 : 0;
            next.rates[key] = new(r.Count+1,r.Hits+hit,.88*r.Recent+hit,.88*r.Weight+1);
        }
        var pre = line.Where(a => a.Board.Length == 0).Select(a => a.Action).ToArray();
        if (pre.Length > 0)
        {
            Note("vpip",pre.Any(a => a.Paid > 0));
            if (pre.Any(a => a.CanRaise)) Note("pfr",pre.Any(a => a.Aggressive));
        }
        foreach (var a in line)
        {
            var p = a.Action;
            if (a.Board.Length == 0)
            {
                if (a.Raises == 1 && p.CanRaise) Note("threeBet",p.Aggressive);
                if (a.Raises > 0 && p.Price > 0) Note("foldRaise",p.Move == Move.Fold);
            }
            else
            {
                if (p.CanRaise) Note("aggression",p.Aggressive);
                if (p.Price > 0) Note("foldBet",p.Move == Move.Fold);
            }
        }
        var bet = line.LastOrDefault(a => a.Board.Length > 0 && a.Action.Aggressive);
        if (bet != null && shown.Length == 2)
        {
            int cat = LocalEquity.Strength(bet.Board,EngineRandom.ConvertSuit(shown[0]),EngineRandom.ConvertSuit(shown[1])) >> 20;
            Note(bet.Bucket, cat <= Math.Min(1,bet.Board.Length - bet.Board.Select(Cards.Rank).Distinct().Count()));
        }
        return next;
    }
}
