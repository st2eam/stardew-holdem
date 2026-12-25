using StardewHoldem.Core;
using System.Text.Json;

internal static class Reference
{
    private sealed record Corpus(Dictionary<string,string[][]> Charts, int[] Board, double[][] Policy, Deal[] Deals);
    private sealed record Deal(int Seed, int N, Round[] Hands);
    private sealed record Round(int Button,int[][] Hole,int[] Board,Step[] Steps,long[] Stacks,long[] Pots,long[] Awards);
    private sealed record Step(int I,string Street,long Pot,long Call,long Raise,long Odds,string Ai,long Amount,
        double[]? Ev,string Action,long To);
    public static void Run()
    {
        string at = "reference";
        void Check(bool pass,string what)
        {
            if (!pass) throw new Exception($"{at}: {what}");
        }
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"../../../reference.json"));
        var data = JsonSerializer.Deserialize<Corpus>(json,new JsonSerializerOptions { PropertyNameCaseInsensitive=true })!;
        foreach (var (pos,chart) in data.Charts)
        for (int i=0;i<13;i++)
        for (int j=0;j<13;j++)
            Check(OpeningChart.Entry(pos,14-Math.Min(i,j),14-Math.Max(i,j),i<j)==chart[i][j][0],pos);

        var hands = LocalEquity.Combinations(data.Board);
        double[] Prior(double power)
        {
            var result = new double[52*52];
            foreach(var h in hands) result[h.Key]=Math.Pow(h.Prior,power);
            return result;
        }
        var solve=RiverSolver.Solve(hands,100,75,Prior(1.4),Prior(.85),default);
        double diff=0;
        for(int i=0;i<hands.Length;i++)
            diff=Math.Max(diff,Math.Max(Math.Abs(solve.Bet[i]-data.Policy[i][0]),Math.Abs(solve.Call[i]-data.Policy[i][1])));
        Console.WriteLine($"River max policy difference {diff:G4}");
        Check(hands.Length==1081 && diff < 1e-6,"CFR+");
        int decisions=0, rounds=0, estimates=0;
        foreach (var deal in data.Deals)
        {
            var t = new PokerTable(20000,deal.Seed);
            var ai = new Strategy();
            for (int i=0;i<deal.N;i++) t.Join("p:"+i,"guest");
            foreach (var hand in deal.Hands)
            {
                rounds++;
                t.Tick(7,Array.Empty<string>());
                var st=t.View("");
                at=$"{deal.Seed} hand {st.Hand}";
                Check(st.Button==hand.Button,"button");
                for(int i=0;i<deal.N;i++)
                    Check(t.View("p:"+i).Players[i].Hole.Select(EngineRandom.ConvertSuit).SequenceEqual(hand.Hole[i]),"hole");
                foreach (var step in hand.Steps)
                {
                    string id = "p:"+step.I;
                    var v = t.View(id);
                    at=$"{deal.Seed} hand {v.Hand} step {v.Plays.Length} {step.Street}";
                    Check(v.Actor==step.I && v.Phase.ToString().ToLowerInvariant()==step.Street,"turn");
                    Check(v.Total==step.Pot && v.Legal.Call==step.Call && (v.Legal.CanRaise?Math.Min(v.Legal.Min,v.Legal.Max):0)==step.Raise,"legal");
                    Check((v.PotOdds()?.Available??0)==step.Odds,"odds");
                    Check(v.Players.Where((p,i)=>i!=step.I).All(p=>p.Hole.Length==0 && p.Best.Length==0),"private");
                    Move Parse(string text) => text=="raise" && v.Current==0 ? Move.Bet : Enum.Parse<Move>(text,true);
                    var choice=ai.Decide(v);
                    Check(choice.Move==Parse(step.Ai) && choice.To==step.Amount,$"expected {step.Ai} {step.Amount} got {choice}");
                    decisions++;
                    if(step.Ev!=null)
                    {
                        var board = v.Board.Select(EngineRandom.ConvertSuit).ToArray();
                        var hole = v.Players[step.I].Hole.Select(EngineRandom.ConvertSuit).ToArray();
                        var ranges = new Ranges(v,board,hole,Observation.Line(v,board),v.Players.Select(_=>new Profile()).ToArray());
                        var value = Value.Evaluate(v,board,hole,ranges,step.Raise==0?Array.Empty<long>():new[]{step.Raise},false,"reference",default);
                        double[] actual = {value.Samples,value.Equity,value.Passive,value.Candidates.FirstOrDefault()?.Ev??0};
                        for(int k=0;k<actual.Length;k++) Check(Math.Abs(actual[k]-step.Ev[k])<1e-6,$"EV[{k}] {actual[k]} vs {step.Ev[k]}");
                        estimates++;
                    }
                    Check(t.Play(id,v.Hand,v.Plays.Length,Parse(step.Action),step.To),"play");
                }
                var end=t.View("");
                Check(end.Phase==Street.Result && end.Board.Select(EngineRandom.ConvertSuit).SequenceEqual(hand.Board),"board");
                Check(end.Pots.Select(p=>p.Value).SequenceEqual(hand.Pots) && end.Players.Select(p=>p.Stack).SequenceEqual(hand.Stacks),"settle");
                for(int i=0;i<deal.N;i++) Check(end.Pots.Sum(p=>p.Award(i))==hand.Awards[i],"award");
                ai.Observe(end);
            }
        }
        Console.WriteLine($"PASS TypeScript parity: 845 chart entries, 1081 river combos, {rounds} hands, {decisions} decisions, {estimates} EV samples");
    }
}
