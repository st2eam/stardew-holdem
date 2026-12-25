using System.Numerics;

namespace StardewHoldem.Core;

// Same UTF-16 seed hash and mulberry32 stream as game-engine/core/rng.ts.
// Dealing and AI rollouts have independent instances. No seed enters TableView.
internal sealed class EngineRandom
{
    private uint state;
    public EngineRandom(string seed)
    {
        uint h = 1779033703u ^ (uint)seed.Length;
        foreach (char c in seed) h = BitOperations.RotateLeft(unchecked((h ^ c) * 3432918353u), 13);
        state = h == 0 ? 1 : h;
    }

    public double Next()
    {
        unchecked
        {
            state += 0x6d2b79f5;
            uint t = (state ^ (state >> 15)) * (1 | state);
            t ^= t + (t ^ (t >> 7)) * (61 | t);
            return (t ^ (t >> 14)) / 4294967296.0;
        }
    }

    public int Index(int count) => (int)(Next() * count);
    // Source deck order c,d,h,s. Preserve the saloon sprite indices s,h,d,c.
    public static int ConvertSuit(int c) => (3 - c / 13) * 13 + c % 13;
    public int[] Deal()
    {
        int[] deck = Enumerable.Range(0,52).Select(ConvertSuit).ToArray();
        for (int i = 51; i > 0; i--)
        {
            int j = Index(i + 1);
            (deck[i],deck[j]) = (deck[j],deck[i]);
        }
        return deck;
    }
}
