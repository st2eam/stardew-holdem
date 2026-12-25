namespace StardewHoldem.Core;

// Restricted HU river: check through or bet one size against call/fold.
// Alternating CFR+ with linear averaging. The hero is looked up only after solving.
internal static class RiverSolver
{
    private sealed class Policy(int count)
    {
        public readonly double[] Play = Enumerable.Repeat(.5,count).ToArray();
        private readonly double[] aggressive = new double[count], passive = new double[count];
        public void Update(int i, double edge)
        {
            double p = Play[i];
            double a = aggressive[i] = Math.Max(0, aggressive[i] + (1-p) * edge);
            double b = passive[i] = Math.Max(0, passive[i] - p * edge);
            Play[i] = a + b > 0 ? a / (a+b) : .5;
        }
    }

    private sealed class Reach(Combo[] hands)
    {
        public readonly double[] Total = new double[hands.Length], Won = new double[hands.Length];
        private readonly double[] weights = new double[hands.Length], cards = new double[52], prefix = new double[52];
        public void Calculate(double[] prior, double[]? play = null)
        {
            Array.Clear(cards);
            Array.Clear(prefix);
            double mass = 0, sum = 0;
            for (int i = 0; i < hands.Length; i++)
            {
                var h = hands[i];
                double w = weights[i] = prior[h.Key] * (play?[i] ?? 1);
                mass += w;
                cards[h.A] += w;
                cards[h.B] += w;
            }
            for (int start = 0; start < hands.Length;)
            {
                int end = start + 1;
                while (end < hands.Length && hands[start].Score == hands[end].Score) end++;
                // Split ties into two half-passes. Subtract both blockers and add the overlap back.
                for (int half = 0; half <= 1; half++)
                {
                    for (int i = start; i < end; i++)
                    {
                        var h = hands[i];
                        double w = weights[i] / 2;
                        sum += w;
                        prefix[h.A] += w;
                        prefix[h.B] += w;
                    }
                    if (half != 0) continue;
                    for (int i = start; i < end; i++)
                    {
                        var h = hands[i];
                        Total[i] = mass - cards[h.A] - cards[h.B] + weights[i];
                        Won[i] = sum - prefix[h.A] - prefix[h.B] + weights[i]/2;
                    }
                }
                start = end;
            }
        }
    }

    public static (double[] Bet, double[] Call) Solve(Combo[] hands, long pot, long bet,
        double[] bettors, double[] callers, CancellationToken cancel)
    {
        int n = hands.Length;
        var b = new Policy(n);
        var c = new Policy(n);
        var check = new Reach(hands);
        var active = new Reach(hands);
        check.Calculate(callers);
        double[] bets = new double[n], calls = new double[n];
        int total = 0;
        for (int step = 1; step <= 64; step++)
        {
            cancel.ThrowIfCancellationRequested();
            active.Calculate(callers,c.Play);
            double Payoff(int i) => (pot + 2*bet) * active.Won[i] - bet * active.Total[i];
            for (int i = 0; i < n; i++)
                b.Update(i, pot * (check.Total[i] - active.Total[i]) + Payoff(i) - pot * check.Won[i]);
            active.Calculate(bettors,b.Play);
            for (int i = 0; i < n; i++)
            {
                c.Update(i,Payoff(i));
                bets[i] += step * b.Play[i];
                calls[i] += step * c.Play[i];
            }
            total += step;
        }
        for (int i = 0; i < n; i++) { bets[i] /= total; calls[i] /= total; }
        return (bets,calls);
    }
}
