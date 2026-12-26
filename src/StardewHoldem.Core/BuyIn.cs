namespace StardewHoldem.Core;

public interface IChipWallet
{
    bool TrySpend(int gold);
    void Credit(long gold);
}

public sealed partial class PokerTable
{
    private sealed record Receipt(IChipWallet Wallet, int Paid);
    private readonly Dictionary<string, Receipt> receipts = new();
    private readonly Dictionary<string, Guid> offers = new();

    // Each player sees only their own single-use offer. A delayed click must never
    // buy a seat on a different day, or buy again after cancelling the queue.
    private Guid Offer(string id)
    {
        if (!id.StartsWith("p:", StringComparison.Ordinal) || IsPresent(id)) return Guid.Empty;
        if (!offers.TryGetValue(id, out Guid offer)) offers[id] = offer = Guid.NewGuid();
        return offer;
    }

    public bool Purchase(string id, string name, int amount, Guid offer, bool host, IChipWallet wallet)
    {
        if (offer == Guid.Empty || offers.GetValueOrDefault(id) != offer || IsPresent(id)) return false;
        offers.Remove(id);
        bool setPrice = host && CanConfigure;
        if (amount != Chips.Normalize(amount) || !setPrice && amount != (Locked ? BuyIn : NextBuy)
            || !wallet.TrySpend(amount)) return false;
        if (setPrice) NextBuy = amount;
        receipts.Add(id, new(wallet,amount));
        pending.Add(new Seat(id, name, amount));
        version++;
        return true;
    }

    private void Redeem(string id, long? stack = null)
    {
        if (!receipts.TryGetValue(id,out var receipt)) return;
        long gold = stack ?? receipt.Paid;
        if (gold > 0) receipt.Wallet.Credit(gold);
        receipts.Remove(id);
    }

    // At the hard day boundary void only the unfinished hand. A completed
    // showdown has already applied payouts even while the result is visible.
    public void Close()
    {
        CancelDecision();
        EndFarewell();
        talk.Clear();
        foreach (var p in pending) Redeem(p.Id);
        for (int i = 0; i < seats.Count; i++)
            if (!seats[i].Bot)
                Redeem(seats[i].Id, hand != null && hand.Phase != Street.Result ? hand.Start[i] : seats[i].Stack);
        offers.Clear();
        pending.Clear();
        seats.Clear();
        leaving.Clear();
        disconnected.Clear();
        invitations.Clear();
        hand = null;
        foreach (string id in visitors.ToArray()) ReleaseVisitor(id);
        version++;
    }
}
