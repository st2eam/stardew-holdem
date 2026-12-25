using StardewHoldem.Core;
using StardewValley;

namespace StardewHoldem;

// The host binds a receipt to the same net field that Farmer.Money reads.
// Changing Farmer.Money directly is local-only and counts cash-outs as earnings.
internal sealed class FarmWallet : IChipWallet
{
    private readonly Netcode.NetIntDelta balance;
    private readonly string key;
    private readonly Farmer owner;
    public FarmWallet(Farmer farmer)
    {
        owner = Game1.MasterPlayer;
        balance = owner.team.GetMoney(farmer);
        key = "st2eam.StardewHoldem/credit/" +
            (owner.team.useSeparateWallets.Value ? farmer.UniqueMultiplayerID.ToString() : "shared");
    }

    public bool TrySpend(int gold)
    {
        if (gold <= 0 || balance.Value < gold) return false;
        balance.Value -= gold;
        return true;
    }

    // Keep any winnings above the native Int32 wallet limit until there is room.
    public void Credit(long gold)
    {
        long due = gold;
        if (owner.modData.TryGetValue(key, out var saved) && long.TryParse(saved,out long n) && n > 0)
            due += n;
        if (due <= 0) return;
        long credit = Math.Min(due, (long)int.MaxValue - balance.Value);
        if (credit > 0) balance.Value = checked((int)(balance.Value + credit));
        if (credit == due) owner.modData.Remove(key);
        else if (credit > 0 || gold > 0) owner.modData[key] = (due - credit).ToString();
    }
}
