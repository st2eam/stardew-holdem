namespace StardewHoldem.Core;

// These DTOs are the only states exposed to UI, bots and network peers.
public sealed class PlayerView
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public long Stack { get; set; }
    public long Bet { get; set; }
    public long HandBet { get; set; }
    public long Refund { get; set; }
    public bool AllIn { get; set; }
    public long Net { get; set; }
    public bool Folded { get; set; }
    public bool Leaving { get; set; }
    public int[] Hole { get; set; } = Array.Empty<int>();
    public int[] Best { get; set; } = Array.Empty<int>();
}

public sealed class TableView
{
    public int Hand { get; set; }
    public int Version { get; set; }
    public TableRemark? Remark { get; set; }
    public int BuyIn { get; set; }
    public int NextBuy { get; set; }
    public bool Locked { get; set; }
    public bool CanConfigure { get; set; }
    public Guid OfferId { get; set; }
    public int Queue { get; set; }
    public int Button { get; set; } = -1;
    public int Actor { get; set; } = -1;
    public Street Phase { get; set; }
    public long Total { get; set; }
    public long Current { get; set; }
    public long Blind { get; set; }
    public double Seconds { get; set; }
    public Options Legal { get; set; } = new(0, 0, 0, false);
    public PlayerView[] Players { get; set; } = Array.Empty<PlayerView>();
    public int[] Board { get; set; } = Array.Empty<int>();
    public Play[] Plays { get; set; } = Array.Empty<Play>();
    public Pot[] Pots { get; set; } = Array.Empty<Pot>();
    public int Small => Players.Length == 2 ? Button : Button < 0 ? -1 : (Button + 1) % Players.Length;
    public int Big => Small < 0 ? -1 : (Small + 1) % Players.Length;
    public (long Available, double Required)? PotOdds()
    {
        if (Actor < 0 || Legal.Call <= 0) return null;
        long cap = Players[Actor].HandBet + Legal.Call;
        long available = cap + Players.Where((_,i) => i != Actor).Sum(p => Math.Min(cap, p.HandBet));
        return (available, (double)Legal.Call / available);
    }
    public int Find(string id) => Array.FindIndex(Players, p => p.Id == id);
}

// Host-only callbacks run synchronously between hands. No NPC or invitation data
// crosses the network until the villager is physically present and seated.
public enum Arrival { Unavailable, Local, Visitor }
public interface ITableGuests
{
    Arrival TrySeat(string name);
    void Return(string name, bool walk = false);
    void Declined(string name, bool full);
}

public sealed partial class PokerTable
{
    private readonly List<Seat> seats = new();
    private readonly List<Seat> pending = new();
    private readonly List<string> invitations = new();
    private readonly HashSet<string> visitors = new();
    public ITableGuests? Guests { get; init; }
    public int InvitationSlots => Math.Max(0, 6 - seats.Count - pending.Count - invitations.Count);
    public bool IsInvited(string name) => invitations.Contains(name);
    public bool IsBusted(string name) => busted.Contains("n:" + name);

    public bool Invite(string name)
    {
        if (Guests == null || string.IsNullOrWhiteSpace(name) || InvitationSlots == 0 ||
            IsBusted(name) || IsPresent("n:" + name) || IsInvited(name)) return false;
        invitations.Add(name);
        return true;
    }

    public bool CancelInvite(string name) => invitations.Remove(name);

    private void ReleaseVisitor(string id, bool walk = false)
    {
        if (visitors.Remove(id)) Guests!.Return(id[2..], walk);
    }

    private readonly HashSet<string> leaving = new();
    private readonly HashSet<string> busted = new();
    private readonly Dictionary<string,int> visits = new();
    private readonly Dictionary<string,double> disconnected = new();
    private readonly Random random;
    private readonly Strategy ai = new();
    private readonly EngineRandom dealer;
    public bool BackgroundDecisions { get; init; }
    private CancellationTokenSource? cancellation;
    private Task<BotChoice>? thinking;
    private readonly TableTalk talk;
    public bool LateNight { get; set; }
    private (int Hand, int Seq, int Actor) turn;
    public int Recoveries { get; private set; }

    public void CancelDecision()
    {
        cancellation?.Cancel();
        cancellation?.Dispose();
        cancellation = null;
        thinking = null;
    }
    private Hand? hand;
    private double until;
    private int number, version;
    private string[] buttonOrder = Array.Empty<string>();
    public int BuyIn { get; private set; } = 1000;
    public int NextBuy { get; private set; }
    public bool Locked => seats.Any(p => !p.Bot);
    public IReadOnlyList<Seat> Seats => seats;
    public bool HasWaiters => pending.Count != 0;
    public int Revision => version;
    public int HandNumber => number;
    public bool IsPlaying => hand?.Actor >= 0;
    public bool CanConfigure => !Locked && !HasWaiters;
    public bool IsPresent(string id) => seats.Any(p => p.Id == id) || pending.Any(p => p.Id == id);

    public PokerTable(int buy = 1000, int? seed = null)
    {
        NextBuy = Chips.Normalize(buy);
        talk = new TableTalk(new Random(seed.HasValue ? seed.Value ^ 0x18D7C4 : Random.Shared.Next()));
        random = seed.HasValue ? new Random(seed.Value) : new Random();
        dealer = new EngineRandom(seed?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? Guid.NewGuid().ToString("N"));
    }

    public bool Configure(int buy)
    {
        if (!CanConfigure || buy < 1 || buy > Chips.MaxBuy) return false;
        NextBuy = Chips.Normalize(buy);
        version++;
        return true;
    }

    // Unfunded seats for deterministic engine tests only.
    internal bool Join(string id, string name)
    {
        if (!id.StartsWith("p:", StringComparison.Ordinal) || IsPresent(id)) return false;
        pending.Add(new Seat(id, name, 0));
        version++;
        return true;
    }

    public void Leave(string id)
    {
        offers.Remove(id);
        bool changed = pending.RemoveAll(s => s.Id == id) > 0;
        if (changed) Redeem(id);
        if (seats.Any(s => s.Id == id)) changed |= leaving.Add(id);
        disconnected.Remove(id);
        if (changed) version++;
    }

    public void Disconnect(string id)
    {
        offers.Remove(id);
        if (pending.Any(p => p.Id == id)) Leave(id);
        if (seats.Any(p => p.Id == id)) disconnected.TryAdd(id, 30);
    }

    public void Reconnect(string id) => disconnected.Remove(id);
    public bool IsDisconnected(string id) => disconnected.ContainsKey(id);

    // The sequence is local to the hand. A queue change never invalidates a legal play.
    public bool Play(string id, int serial, int sequence, Move move, long to = 0)
    {
        if (hand == null || serial != number || hand.History.Count != sequence ||
            leaving.Contains(id) || disconnected.ContainsKey(id) || !hand.Act(id, move, to)) return false;
        OnAdvance();
        return true;
    }

    private void OnAdvance(ReadStrength strength = ReadStrength.Ordinary)
    {
        version++;
        CancelDecision();
        if (hand == null) return;
        var visible = View("");
        talk.Advance(visible, strength, LateNight);
        if (hand.Phase == Street.Result)
        {
            ai.Observe(visible);
            until = 6;
        }
        else
        {
            var player = hand.Seats[hand.Actor];
            until = player.Bot ? 1.15 + random.NextDouble() * 0.85 : 30;
            if (player.Bot && BackgroundDecisions)
            {
                var snapshot = View(player.Id);
                var bot = ai.Snapshot();
                turn = (number, hand.History.Count, hand.Actor);
                cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                var token = cancellation.Token;
                thinking = Task.Run(() => bot.Choose(snapshot, token), token);
            }
        }
    }

    // Only here may the roster, chip denomination or dealer change.
    private void Boundary(IReadOnlyCollection<string> villagers)
    {
        var ids = villagers.Select(name => "n:" + name).ToHashSet();
        var before = seats.Select(s => s.Id).ToArray();
        bool hadHumans = Locked;
        string? previousBig = hand?.Seats[hand.Big].Id;
        if (hand != null)
        {
            buttonOrder = Enumerable.Range(1, seats.Count)
                .Select(i => seats[(hand.Button + i) % seats.Count].Id).ToArray();
            hand = null;
            talk.Clear();
            version++;
        }
        foreach (var s in seats.Where(s => s.Bot && s.Stack == 0)) busted.Add(s.Id);
        foreach (var s in seats.Where(s => !s.Bot && (s.Stack == 0 || leaving.Contains(s.Id))))
            Redeem(s.Id, s.Stack);
        seats.RemoveAll(s => s.Stack == 0 || leaving.Contains(s.Id) || (s.Bot && !ids.Contains(s.Id)));
        leaving.Clear();
        foreach (var key in disconnected.Keys.ToArray())
            if (seats.All(s => s.Id != key)) disconnected.Remove(key);

        if (!Locked && HasWaiters && BuyIn != NextBuy)
        {
            var scaled = Chips.Rebase(seats.Select(s => s.Stack).ToArray(), BuyIn, NextBuy);
            for (int i = 0; i < seats.Count; i++) seats[i].Stack = scaled[i];
            seats.RemoveAll(s => s.Stack == 0);
            BuyIn = NextBuy;
        }
        while (pending.Count > 0)
        {
            if (seats.Count == 6)
            {
                int i = seats.FindLastIndex(s => s.Bot);
                if (i < 0) break;
                seats.RemoveAt(i);
            }
            Seat newcomer = pending[0];
            pending.RemoveAt(0);
            newcomer.Stack = BuyIn;
            seats.Add(newcomer);
        }
        // An observer closing the menu isn't the last seated human leaving.
        bool lastLeft = hadHumans && !Locked;
        if (lastLeft) seats.RemoveAll(s => visitors.Contains(s.Id));
        foreach (var id in visitors.Where(id => !IsPresent(id)).ToArray())
        {
            ids.Remove(id); // the saloon snapshot was taken before the return trip
            ReleaseVisitor(id,lastLeft);
        }
        void AddBot(string id)
        {
            seats.Add(new Seat(id, id[2..], BuyIn));
            visits[id] = visits.GetValueOrDefault(id) + 1;
        }
        foreach (var name in invitations)
        {
            string id = "n:" + name;
            ids.Remove(id);
            if (seats.Count == 6 || lastLeft || IsBusted(name) || IsPresent(id))
            {
                Guests!.Declined(name, seats.Count == 6);
                continue;
            }
            var arrival = Guests!.TrySeat(name);
            if (arrival == Arrival.Unavailable) continue;
            if (arrival == Arrival.Visitor) visitors.Add(id);
            AddBot(id);
        }
        invitations.Clear();
        if (!Locked)
        {
            foreach (string id in ids.Where(id => !busted.Contains(id) && seats.All(s => s.Id != id))
                         .OrderBy(id => visits.GetValueOrDefault(id)).ThenBy(id => id, StringComparer.Ordinal)
                         .Take(6 - seats.Count).ToArray())
                AddBot(id);
        }
        if (!before.SequenceEqual(seats.Select(s => s.Id))) version++;
        if (seats.Count < 2 || disconnected.Count != 0) return;
        int button = -1;
        foreach (string id in buttonOrder)
        {
            button = seats.FindIndex(s => s.Id == id);
            if (button >= 0) break;
        }
        int[] deck = dealer.Deal();
        if (button < 0) button = dealer.Index(seats.Count);
        // When a third player busts, the previous BB must not post again.
        if (seats.Count == 2 && seats[1-button].Id == previousBig) button = 1 - button;
        hand = new Hand(seats.ToArray(), button, Chips.BigBlind(BuyIn), random, deck);
        number++;
        OnAdvance();
    }

    public void Tick(double seconds, IReadOnlyCollection<string> villagers, bool allowNew = true, bool background = false)
    {
        foreach (var id in disconnected.Keys.ToArray())
        {
            disconnected[id] -= seconds;
            if (disconnected[id] <= 0) Leave(id);
        }
        until -= seconds;
        if (talk.Tick(seconds)) version++;
        if (!allowNew && invitations.Count > 0)
        {
            foreach (string name in invitations) Guests!.Declined(name, false);
            invitations.Clear();
        }
        if (hand == null || hand.Phase == Street.Result)
        {
            if (until <= 0 && allowNew) Boundary(villagers);
            else if (until <= 0 && (seats.Count > 0 || HasWaiters)) Close();
            return;
        }
        Seat player = hand.Seats[hand.Actor];
        if (until > 0 && !leaving.Contains(player.Id)) return;
        if (disconnected.ContainsKey(player.Id)) return;
        if (player.Bot)
        {
            BotChoice choice = default;
            if (!BackgroundDecisions) choice = ai.Choose(View(player.Id));
            else if (thinking != null && turn == (number, hand.History.Count, hand.Actor))
            {
                if (!thinking.IsCompleted && !cancellation!.IsCancellationRequested) return;
                if (thinking.IsCompletedSuccessfully) choice = thinking.Result;
                else if (thinking.IsFaulted) _ = thinking.Exception;
            }
            if (hand.Act(player.Id, choice.Move, choice.To)) { OnAdvance(choice.Strength); return; }
            Recoveries++;
            var call = hand.Legal().Call;
            hand.Act(player.Id, call == 0 ? Move.Check : call <= hand.Total / 8 ? Move.Call : Move.Fold, temporary:true);
            OnAdvance();
            return;
        }
        hand.Act(player.Id, hand.Legal().Call == 0 ? Move.Check : Move.Fold, temporary:true);
        OnAdvance();
    }

    public TableView View(string viewer)
    {
        var h = hand;
        bool done = h?.Phase == Street.Result;
        return new TableView
        {
            Hand = number, Version = version, Remark = talk.Current, BuyIn = BuyIn, NextBuy = NextBuy, Locked = Locked,
            CanConfigure = CanConfigure, OfferId = Offer(viewer),
            Queue = pending.FindIndex(p => p.Id == viewer) + 1,
            Button = h?.Button ?? -1, Actor = h?.Actor ?? -1, Phase = h?.Phase ?? Street.Waiting,
            Total = h?.Total ?? 0, Current = h?.Current ?? 0, Blind = Chips.BigBlind(BuyIn),
            Seconds = Math.Max(0, until),
            Legal = h?.Actor >= 0 && seats[h.Actor].Id == viewer ? h.Legal() : new(0, 0, 0, false),
            Board = h?.Board.ToArray() ?? Array.Empty<int>(), Plays = h?.History.ToArray() ?? Array.Empty<Play>(),
            Pots = h?.Pots.Select(p => p with { Winners = p.Winners.ToArray() }).ToArray() ?? Array.Empty<Pot>(),
            Players = seats.Select((s, i) => new PlayerView
            {
                Id = s.Id, Name = s.Name, Stack = s.Stack,
                HandBet = done ? 0 : h?.Paid[i] ?? 0, Refund = h?.Refunds[i] ?? 0,
                AllIn = h != null && !h.Folded[i] && h.Start[i] == h.Paid[i],
                Bet = done ? 0 : h?.Bets[i] ?? 0, Net = done ? s.Stack - h!.Start[i] : 0,
                Folded = h?.Folded[i] ?? false, Leaving = leaving.Contains(s.Id),
                Hole = h?.Visible(i, viewer) ?? Array.Empty<int>(),
                Best = done && h!.Showdown ? h.Best[i].ToArray() : Array.Empty<int>()
            }).ToArray()
        };
    }
}
