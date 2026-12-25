namespace StardewHoldem.Core;

// boardgames/src/lib/texas-holdem/strategy.ts. Suited above diagonal, A..2.
internal static class OpeningChart
{
    public static char Entry(string position, int hi, int lo, bool suited)
    {
        var rows = position switch
        {
            "UTG" => Utg, "HJ" => Hj, "BTN" => Btn, "SB" => Sb, _ => Co
        };
        return rows[14 - (suited ? hi : lo)][14 - (suited ? lo : hi)];
    }

    private static readonly string[] Utg =
    {
        "RRRRRRRRRRRRR",
        "RRRRRRMFFFFFF",
        "RRRRRRFFFFFFF",
        "RMFRRRFFFFFFF",
        "RFFFRRFFFFFFF",
        "FFFFFRRFFFFFF",
        "FFFFFFRRFFFFF",
        "FFFFFFFRRFFFF",
        "FFFFFFFFRRFFF",
        "FFFFFFFFFRMFF",
        "FFFFFFFFFFRFF",
        "FFFFFFFFFFFRF",
        "FFFFFFFFFFFFR"
    };

    private static readonly string[] Hj =
    {
        "RRRRRRRRRRRRR",
        "RRRRRRRMFFFFF",
        "RRRRRRFFFFFFF",
        "RRMRRRFFFFFFF",
        "RMFFRRRFFFFFF",
        "FFFFFRRRFFFFF",
        "FFFFFFRRRFFFF",
        "FFFFFFFRRRFFF",
        "FFFFFFFFRRMFF",
        "FFFFFFFFFRRFF",
        "FFFFFFFFFFRMF",
        "FFFFFFFFFFFRF",
        "FFFFFFFFFFFFR"
    };

    private static readonly string[] Co =
    {
        "RRRRRRRRRRRRR",
        "RRRRRRRRRFFFF",
        "RRRRRRRFFFFFF",
        "RRRRRRRFFFFFF",
        "RRMFRRRRFFFFF",
        "MFFFFRRRRFFFF",
        "MFFFFFRRRMFFF",
        "FFFFFFFRRRMFF",
        "FFFFFFFFRRRMF",
        "FFFFFFFFFRRRF",
        "FFFFFFFFFFRRM",
        "FFFFFFFFFFFRR",
        "FFFFFFFFFFFFR"
    };

    private static readonly string[] Btn =
    {
        "RRRRRRRRRRRRR",
        "RRRRRRRRRRRRR",
        "RRRRRRRRRRRMF",
        "RRRRRRRRMFFFF",
        "RRRRRRRRRFFFF",
        "RRMFFRRRRRMFF",
        "RMFFFFRRRRRFF",
        "RFFFFFFRRRRRF",
        "RFFFFFFFRRRRR",
        "RFFFFFFFFRRRR",
        "RFFFFFFFFFRRR",
        "RFFFFFFFFFFRR",
        "RFFFFFFFFFFFR"
    };

    private static readonly string[] Sb =
    {
        "RRRRRRRRRRRRR",
        "RRRRRRRRRRRRM",
        "RRRRRRRRMMFFF",
        "RRRRRRRMMFFFF",
        "RRRRRRRRRMFFF",
        "RRMFFRRRRRRFF",
        "RMFFFFRRRRRMF",
        "RFFFFFFRRRRRM",
        "RFFFFFFFRRRRR",
        "RFFFFFFFMRRRR",
        "RFFFFFFFFMRRR",
        "RFFFFFFFFFFRR",
        "RFFFFFFFFFFFR"
    };
}
