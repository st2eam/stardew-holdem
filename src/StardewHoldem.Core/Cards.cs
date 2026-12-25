namespace StardewHoldem.Core;

// Card id = suit * 13 + rank - 2. Suits: spades, hearts, diamonds, clubs.
public static class Cards
{
    public static int Rank(int card) => card % 13 + 2;

    public static int[] Shuffle(Random random)
    {
        var deck = Enumerable.Range(0, 52).ToArray();
        Shuffle(deck, random);
        return deck;
    }

    public static void Shuffle(Span<int> deck, Random random)
    {
        for (int i = deck.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }
    }

    // A category nibble followed by descending tie breakers sorts naturally.
    public static int Five(int a, int b, int c, int d, int e)
    {
        Span<byte> counts = stackalloc byte[15];
        counts.Clear();
        counts[Rank(a)]++;
        counts[Rank(b)]++;
        counts[Rank(c)]++;
        counts[Rank(d)]++;
        counts[Rank(e)]++;
        bool flush = a / 13 == b / 13 && a / 13 == c / 13 && a / 13 == d / 13 && a / 13 == e / 13;
        int four = 0, three = 0, pair = 0, pair2 = 0, single = 0, low = 0, high = 0;
        for (int i = 14; i >= 2; i--)
        {
            switch (counts[i])
            {
                case 4: four = i; break;
                case 3: three = i; break;
                case 2: if (pair == 0) pair = i; else pair2 = i; break;
                case 1:
                    single = single * 16 + i;
                    if (high == 0) high = i;
                    low = i;
                    break;
            }
        }
        if (four > 0) return (7 << 20) + four * 16 + single;
        if (three > 0 && pair > 0) return (6 << 20) + three * 16 + pair;
        if (three > 0) return (3 << 20) + three * 256 + single;
        if (pair2 > 0) return (2 << 20) + pair * 256 + pair2 * 16 + single;
        if (pair > 0) return (1 << 20) + pair * 4096 + single;
        int straight = high - low == 4 ? high : single == 0xE5432 ? 5 : 0;
        if (straight > 0) return ((flush ? straight == 14 ? 9 : 8 : 4) << 20) + straight;
        return (flush ? 5 << 20 : 0) + single;
    }

    public static int Best(ReadOnlySpan<int> cards, Span<int> best = default)
    {
        if (cards.Length is < 5 or > 7) throw new ArgumentOutOfRangeException(nameof(cards));
        int score = -1;
        for (int a = 0; a < cards.Length - 4; a++)
        for (int b = a + 1; b < cards.Length - 3; b++)
        for (int c = b + 1; c < cards.Length - 2; c++)
        for (int d = c + 1; d < cards.Length - 1; d++)
        for (int e = d + 1; e < cards.Length; e++)
        {
            int value = Five(cards[a], cards[b], cards[c], cards[d], cards[e]);
            if (value <= score) continue;
            score = value;
            if (best.IsEmpty) continue;
            best[0] = cards[a]; best[1] = cards[b]; best[2] = cards[c];
            best[3] = cards[d]; best[4] = cards[e];
        }
        return score;
    }
}

public static class Chips
{
    // Amounts in the engine, UI and multiplayer protocol are whole chips.
    public const int BuyStep = 200;
    public static int Normalize(int buy) =>
        (Math.Clamp(buy, BuyStep, MaxBuy) + BuyStep/2) / BuyStep * BuyStep;
    public static int BigBlind(int buy) => buy / 100;
    public const int MaxBuy = 100_000_000;
    public static readonly int[] Presets = { 200, 1_000, 10_000, 100_000, 1_000_000 };
    public static string Format(long amount) => amount.ToString("N0");

    // Largest remainders, stable by seat. Round the total once, never each stack separately.
    public static long[] Rebase(long[] amounts, int from, int to)
    {
        var exact = amounts.Select(x => (decimal)x * to / from).ToArray();
        var result = exact.Select(x => (long)x).ToArray();
        var extra = (long)decimal.Round(exact.Sum(), MidpointRounding.AwayFromZero) - result.Sum();
        foreach (int i in Enumerable.Range(0, amounts.Length).OrderByDescending(i => exact[i] - result[i]).Take((int)extra))
            result[i]++;
        return result;
    }
}
