using System.Numerics;
using System.Runtime.CompilerServices;
[assembly: InternalsVisibleTo("StardewHoldem.Tests")]

namespace StardewHoldem.Core;

// All strategy internals use source order c,d,h,s. Settlement uses Cards.Best independently.
internal readonly record struct Combo(int A, int B, int Score, double Prior, bool Draw)
{
    public int Key => A * 52 + B;
    public bool Blocks(int[] hole) => A == hole[0] || A == hole[1] || B == hole[0] || B == hole[1];
}

internal static class LocalEquity
{
    public static int Key(int[] hole) => Math.Min(hole[0],hole[1]) * 52 + Math.Max(hole[0],hole[1]);
    private static int Top(int mask) => 31 - BitOperations.LeadingZeroCount((uint)mask);
    private static int Straight(int mask)
    {
        if ((mask & 16384) != 0) mask |= 2;
        int adjacent = mask & (mask << 1);
        return Top(adjacent & (adjacent << 2) & (mask << 4));
    }

    private static int Kickers(int mask, int count)
    {
        int result = 0;
        while (count-- > 0)
        {
            int rank = Top(mask);
            result = result * 16 + rank;
            mask ^= 1 << rank;
        }
        return result;
    }

    public static int Strength(ReadOnlySpan<int> board, int a, int b)
    {
        const int unit = 1 << 20;
        Span<int> suits = stackalloc int[4];
        suits.Clear();
        int ranks = 0, pairs = 0, trips = 0, quads = 0;
        for (int i = -2; i < board.Length; i++)
        {
            int c = i == -2 ? a : i == -1 ? b : board[i];
            int bit = 1 << Cards.Rank(c);
            quads |= trips & bit;
            trips |= pairs & bit;
            pairs |= ranks & bit;
            ranks |= bit;
            suits[c / 13] |= bit;
        }
        int flush = 0;
        foreach (int suit in suits)
        {
            if (BitOperations.PopCount((uint)suit) < 5) continue;
            int high = Straight(suit);
            if (high > 0) return 8 * unit + high;
            flush = 5 * unit + Kickers(suit,5);
        }
        if (quads != 0) return 7 * unit + Top(quads) * 16 + Top(ranks ^ quads);
        int trip = Top(trips);
        if (trips != 0 && pairs != 1 << trip) return 6 * unit + trip * 16 + Top(pairs ^ (1 << trip));
        if (flush != 0) return flush;
        int straight = Straight(ranks);
        if (straight > 0) return 4 * unit + straight;
        if (trips != 0) return 3 * unit + trip * 256 + Kickers(ranks ^ trips,2);
        if ((pairs & (pairs - 1)) != 0)
        {
            int two = Kickers(pairs,2);
            return 2 * unit + two * 16 + Top(ranks ^ (1 << (two >> 4)) ^ (1 << (two & 15)));
        }
        return pairs != 0 ? unit + Top(pairs) * 4096 + Kickers(ranks ^ pairs,3) : Kickers(ranks,5);
    }

    public static bool HasDraw(int[] board, int a, int b)
    {
        if (board.Length is not (3 or 4)) return false;
        Span<int> suits = stackalloc int[4];
        suits.Clear();
        int mask = 0;
        for (int i = -2; i < board.Length; i++)
        {
            int c = i == -2 ? a : i == -1 ? b : board[i];
            mask |= 1 << Cards.Rank(c);
            suits[c/13]++;
        }
        if (suits[a/13] == 4 || suits[b/13] == 4) return true;
        if (Straight(mask) > 0) return false;
        if ((mask & 16384) != 0) mask |= 2;
        int outs = 0;
        for (int i = 1; i <= 10; i++)
        {
            int missing = (31 << i) & ~mask;
            if ((missing & (missing - 1)) == 0) outs |= missing;
        }
        return (outs & (outs - 1)) != 0;
    }

    private static double Prior(int a, int b)
    {
        int hi = Math.Max(Cards.Rank(a),Cards.Rank(b)), lo = Math.Min(Cards.Rank(a),Cards.Rank(b));
        if (hi == lo) return .58 + .03 * lo;
        bool suited = a/13 == b/13, connected = hi-lo <= 2;
        if (hi == 14 && lo >= 12) return 1;
        if (lo >= 10) return suited ? .9 : .61;
        if (hi == 14) return suited ? .79 : .32;
        if (suited && (connected || hi >= 12)) return .5;
        return suited || connected && lo >= 6 ? .21 : .065;
    }

    public static Combo[] Combinations(int[] board)
    {
        var hands = new List<Combo>(1326);
        for (int a = 0; a < 51; a++)
        {
            if (board.Contains(a)) continue;
            for (int b = a+1; b < 52; b++)
                if (!board.Contains(b))
                    hands.Add(new(a,b, board.Length == 0 ? 0 : Strength(board,a,b), Prior(a,b),HasDraw(board,a,b)));
        }
        // Stable order within ties is also the sampling order.
        return hands.OrderBy(c => c.Score).ToArray();
    }

    internal static int Sample(Combo[] hands, double[] cdf, int[] used, int n, EngineRandom rng)
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            double r = rng.Next() * cdf[^1];
            int lo = 0, hi = cdf.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (r < cdf[mid]) hi = mid;
                else lo = mid + 1;
            }
            if (used[hands[lo].A] != n && used[hands[lo].B] != n) return lo;
        }
        // Weighted reservoir conditional on non-conflicting cards.
        double total = 0;
        int chosen = -1;
        for (int i = 0; i < hands.Length; i++)
        {
            if (used[hands[i].A] == n || used[hands[i].B] == n) continue;
            double w = cdf[i] - (i > 0 ? cdf[i-1] : 0);
            total += w;
            if (chosen < 0 || rng.Next() * total < w) chosen = i;
        }
        return chosen >= 0 ? chosen : throw new InvalidOperationException("Conflicting ranges");
    }

    // Standalone equity query used by the source's range and split-pot regressions.
    internal readonly record struct Opponent(double Power,double Pressure,long Cap);

    internal static double ShowdownShare(int[] board,int[] hero,Opponent[] seats,Layer[] layers,EngineRandom rng)
    {
        var hands = Combinations(board).Where(h => !h.Blocks(hero)).ToArray();
        double[] Distribution(Opponent seat)
        {
            var cdf = new double[hands.Length];
            double sum = 0;
            for (int i = 0; i < hands.Length;)
            {
                int end = i+1;
                while (end < hands.Length && hands[end].Score == hands[i].Score) end++;
                double percentile = (double)(i+end)/(2*hands.Length);
                for (; i < end; i++)
                {
                    var h = hands[i];
                    double weight = .12 + 2.9*Math.Pow(percentile,5) + (h.Draw ? .6 : 0);
                    cdf[i] = sum += Math.Pow(h.Prior,seat.Power)*(1 + seat.Pressure*(weight-1));
                }
            }
            return cdf;
        }
        double win = 0, mass = 0;
        long[] caps = seats.Select(s => s.Cap).ToArray();
        Runouts(board,hero,hands,seats.Select(Distribution).ToArray(),rng,(score,others,_,w) =>
        {
            win += w*Value.Share(others,score,caps,layers);
            mass += w;
        },()=>false,default,4096);
        return win / (mass*layers.Sum(l => l.Amount));
    }

    public static int Runouts(int[] board, int[] hole, Combo[] hands, double[][] cdfs, EngineRandom rng,
        Action<int,int[],int[],double> visit, Func<bool> close, CancellationToken cancel, int budget = 2048)
    {
        int count = cdfs.Length, batch = (budget + count) / (count + 1);
        int[] indices = new int[count], scores = new int[count];
        if (board.Length == 5 && count == 1)
        {
            int score = Strength(board,hole[0],hole[1]);
            for (int i = 0; i < hands.Length; i++)
            {
                indices[0] = i;
                scores[0] = hands[i].Score;
                visit(score,scores,indices,cdfs[0][i] - (i == 0 ? 0 : cdfs[0][i-1]));
            }
            return hands.Length;
        }
        var used = new int[52];
        foreach (int c in board.Concat(hole)) used[c] = -1;
        var runout = new int[5];
        board.CopyTo(runout,0);
        for (int n = 1; n <= batch * 2; n++)
        {
            if (n % 64 == 1) cancel.ThrowIfCancellationRequested();
            for (int i = 0; i < count; i++)
            {
                int j = (n+i) % count;
                indices[j] = Sample(hands,cdfs[j],used,n,rng);
                var h = hands[indices[j]];
                used[h.A] = used[h.B] = n;
            }
            for (int i = board.Length; i < 5; i++)
            {
                int c = rng.Index(52);
                for (int k = 0; used[c] == -1 || used[c] == n; k++)
                    c = k < 12 ? rng.Index(52) : (c + 1) % 52;
                used[c] = n;
                runout[i] = c;
            }
            for (int i = 0; i < count; i++)
            {
                var h = hands[indices[i]];
                scores[i] = Strength(runout,h.A,h.B);
            }
            visit(Strength(runout,hole[0],hole[1]), scores,indices,1);
            if (n == batch && !close()) return n;
        }
        return batch * 2;
    }
}
