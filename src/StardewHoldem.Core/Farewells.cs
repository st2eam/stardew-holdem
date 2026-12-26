namespace StardewHoldem.Core;

internal enum DepartureReason { Bust, Schedule, Busy, Seat, Return, Closing }

public sealed partial class PokerTable
{
    private sealed record RosterPlan(Dictionary<string,DepartureReason> Departures,
        Dictionary<string,long>? Scaled, bool LastLeft);

    // Preview and commit use the same rules. Never mutate seats, charge a wallet
    // or move a guest while their original hand is still on screen.
    private RosterPlan PlanRoster(HashSet<string> ids, bool open)
    {
        var departures = new Dictionary<string,DepartureReason>();
        var staying = new List<Seat>();
        foreach (var s in seats)
        {
            if (!s.Bot)
            {
                if (s.Stack > 0 && !leaving.Contains(s.Id)) staying.Add(s);
            }
            else if (s.Stack == 0) departures[s.Id] = DepartureReason.Bust;
            else if (!open) departures[s.Id] = DepartureReason.Closing;
            else if (leaving.Contains(s.Id) || !ids.Contains(s.Id))
                departures[s.Id] = Guests?.HasScheduleChange(s.Name) == true
                    ? DepartureReason.Schedule : DepartureReason.Busy;
            else staying.Add(s);
        }

        bool humanStays = staying.Any(s => !s.Bot);
        bool lastLeft = Locked && !humanStays && !HasWaiters;
        Dictionary<string,long>? scaled = null;
        if (open && !humanStays && HasWaiters && BuyIn != NextBuy)
        {
            var amounts = Chips.Rebase(staying.Select(s => s.Stack).ToArray(),BuyIn,NextBuy);
            scaled = new();
            for (int i=0; i<staying.Count; i++)
            {
                scaled[staying[i].Id] = amounts[i];
                if (amounts[i]==0) departures[staying[i].Id] = DepartureReason.Bust;
            }
            staying.RemoveAll(s => departures.ContainsKey(s.Id));
        }
        // The last bot gives up its seat first. Speak in original seat order below.
        int needed = Math.Max(0,staying.Count + pending.Count - 6);
        foreach (var s in staying.Where(s => s.Bot).Reverse())
        {
            if (needed > 0) { departures[s.Id] = DepartureReason.Seat; needed--; }
            else if (lastLeft && visitors.Contains(s.Id)) departures[s.Id] = DepartureReason.Return;
        }
        return new(departures,scaled,lastLeft);
    }

    private const double FarewellSeconds = 2.5;
    private readonly HashSet<string> saidGoodbye = new();
    private readonly HashSet<string> farewellKeys = new();
    private int remainingSpeakers;
    public bool InFarewell => saidGoodbye.Count != 0;

    private void EndFarewell()
    {
        if (!InFarewell) return;
        saidGoodbye.Clear();
        farewellKeys.Clear();
        talk.Clear();
        until = 0;
        version++;
    }

    private void BetweenHands(double seconds, IReadOnlyCollection<string> villagers, bool open)
    {
        if (!open && seats.Count == 0 && !HasWaiters) return;
        var ids = villagers.Select(name => "n:" + name).ToHashSet();
        var plan = PlanRoster(ids,open);
        if (plan.Departures.Count > 0)
        {
            // Carry over only the part of this tick beyond the six-second result.
            // A waiting table has no result timer and starts a fresh interval.
            double elapsed = InFarewell ? seconds : hand == null ? 0 : -until;
            if (!InFarewell)
            {
                talk.Clear();
                until = FarewellSeconds;
            }
            if (AdvanceFarewells(plan.Departures,elapsed)) return;
        }
        EndFarewell();
        if (open) Boundary(ids,plan);
        else Close();
    }

    private bool AdvanceFarewells(Dictionary<string,DepartureReason> departures, double elapsed)
    {
        // Revalidate pending speakers without restarting the shared deadline.
        // A cancellation can save a seat, or a new waiter can displace another bot.
        var next = seats.Where(s => departures.ContainsKey(s.Id) && !saidGoodbye.Contains(s.Id)).ToArray();
        if (talk.Current is { } line)
        {
            if (departures.ContainsKey(line.Speaker))
            {
                double spent = Math.Min(line.Seconds,elapsed);
                until -= spent;
                elapsed -= spent;
                talk.Tick(spent);
                if (talk.Current is { Seconds: > 1e-9 } && until > 1e-9)
                {
                    if (next.Length > remainingSpeakers) talk.LimitLine(until / (next.Length+1));
                    remainingSpeakers = next.Length;
                    return true;
                }
            }
            else { until -= elapsed; elapsed = 0; }
        }
        for (int i=0; i<next.Length && until > 1e-9; i++)
        {
            var s = next[i];
            double duration = until / (next.Length-i);
            saidGoodbye.Add(s.Id);
            if (elapsed + 1e-9 >= duration)
            {
                elapsed -= duration;
                until -= duration;
                continue;
            }
            until -= elapsed;
            remainingSpeakers = next.Length-i-1;
            talk.Farewell(s,departures[s.Id],duration-elapsed,departures.Count>1,farewellKeys);
            version++;
            return true;
        }
        return false;
    }
}
