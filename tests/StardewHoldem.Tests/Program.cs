using StardewHoldem.Core;
using System.Text.Json;
using System.Text.RegularExpressions;

static void Check(bool test, string name)
{
    if (!test) throw new Exception("FAILED: " + name);
}

var counts = new int[10];
for (int a=0;a<48;a++)
for (int b=a+1;b<49;b++)
for (int c=b+1;c<50;c++)
for (int d=c+1;d<51;d++)
for (int e=d+1;e<52;e++)
    counts[Cards.Five(a,b,c,d,e)>>20]++;
Check(counts.SequenceEqual(new[] {1302540,1098240,123552,54912,10200,5108,3744,624,36,4}), "census");
Check(Cards.Five(12,0,1,2,3) < Cards.Five(0,1,2,3,4), "wheel");
Check(Cards.Best(new[]{12,25,38,11,24,37,1}) == (6<<20)+14*16+13, "two triples");
Console.WriteLine($"PASS {counts.Sum():N0} five-card hands, all ten categories, wheel and seven-card ranking");

var random = new Random(709);
Hand Deal(params long[] stacks) => new(stacks.Select((x,i) => new Seat(i.ToString(),"S",x)).ToArray(),0,10,random);
static void Step(Hand h, Move m, long to=0) => Check(h.Act(h.Seats[h.Actor].Id,m,to), $"{m} to {to}");
var heads = Deal(100,100);
Check(heads.Actor==0 && heads.Small==0 && heads.Big==1, "heads up");
Step(heads,Move.Call);
Check(heads.Actor==1 && heads.Legal().CanRaise, "BB option");
Step(heads,Move.Check);
Check(heads.Actor==1 && heads.Phase==Street.Flop, "postflop");
Step(heads,Move.Bet,30);
Check(!heads.Act("0",Move.Raise,59), "underraise");
Step(heads,Move.Fold);
Check(!heads.Showdown && heads.Pots.Single().Value==20 && heads.Visible(1,"").Length==0, "fold/refund");
var shortBlind = Deal(10,3);
Check(shortBlind.Showdown && shortBlind.Total==6, "short heads up blind");
var shortRaise = Deal(100,37,100,100);
Step(shortRaise,Move.Raise,30); Step(shortRaise,Move.Call); Step(shortRaise,Move.AllIn); Step(shortRaise,Move.Call);
Check(!shortRaise.Legal().CanRaise && shortRaise.Legal().Call==7, "short all in does not reopen");
var cumulative = Deal(100,37,50,100);
Step(cumulative,Move.Raise,30); Step(cumulative,Move.Call); Step(cumulative,Move.AllIn); Step(cumulative,Move.AllIn);
Check(cumulative.Legal().CanRaise && cumulative.Legal().Min==70, "cumulative reopen");
var side = Deal(100,300,500);
Step(side,Move.AllIn); Step(side,Move.AllIn); Step(side,Move.Call);
Check(side.Pots.Select(p=>p.Value).SequenceEqual(new long[]{300,400}) && side.Seats[2].Stack>=200, "side pots");
var splitDeck = Cards.Shuffle(random);
var forced = new[]{0,1,2,3,4,5,6,8,9,10,7,11,13,12};
var split = new Hand(Deal(100,100,100).Seats.Select(p=>new Seat(p.Id,"",100)).ToArray(),
    0,10,random,forced.Concat(splitDeck.Except(forced)).ToArray());
Step(split,Move.Call); Step(split,Move.Fold); Step(split,Move.Check);
while(split.Actor>=0) Step(split,Move.Check);
Check(split.Seats[0].Stack==102 && split.Seats[2].Stack==103 && split.Pots.Single().Category==9 && split.Pots[0].Value==25, "odd chip left of button");
var layers = Deal(50,100,200,400);
Step(layers,Move.AllIn); Step(layers,Move.AllIn); Step(layers,Move.AllIn); Step(layers,Move.Call);
Check(layers.Pots.Select(p=>p.Value).SequenceEqual(new long[]{200,150,200}),"three distinct layers");
Check(layers.Pots[1].Winners.All(i=>i!=0) && layers.Pots[2].Winners.All(i=>i>1),"eligibility");
var cold = Deal(100,100,100);
Step(cold,Move.Call); Step(cold,Move.Fold); Step(cold,Move.Check);
Step(cold,Move.Bet,20); Step(cold,Move.Call);
while(cold.Actor>=0) Step(cold,Move.Check);
Check(cold.Pots.Count==1 && cold.Pots[0].Value==65, "dead money merged before splitting");
Check(Chips.Rebase(new long[]{1500,800,700},1000,2000).SequenceEqual(new long[]{3000,1600,1400}),"rebase");
Check(Chips.Rebase(new long[]{1,1,1},3,2).Sum()==2,"rounding");
Console.WriteLine("PASS heads up, short raises and blinds, reopening, side pots, ties, odd chips and rebase");

for (int trial=0; trial<10000;trial++)
{
    int n = random.Next(2,7);
    var h = Deal(Enumerable.Range(0,n).Select(_ => (long)random.Next(1,300)).ToArray());
    int steps = 0;
    while (h.Actor>=0)
    {
        Check(steps++ < 200, "progress");
        Check(h.Start.Sum()==h.Total+h.Seats.Sum(s=>s.Stack) && h.Seats.All(s=>s.Stack>=0), "in-hand accounting");
        var op=h.Legal();
        var roll=random.Next(100);
        if (roll<18 && op.Call>0) Step(h,Move.Fold);
        else if (roll<38 && op.CanRaise)
            Step(h,h.Current>0? Move.Raise:Move.Bet,Math.Min(op.Max,op.Min+random.Next(0,30)));
        else if (roll<51 && op.CanRaise) Step(h,Move.AllIn);
        else Step(h,op.Call>0?Move.Call:Move.Check);
    }
    Check(h.Pots.SelectMany(p=>p.Winners).All(i=>!h.Folded[i]), "no folded winner");
    Check(h.Seats.Sum(s=>s.Stack)==h.Start.Sum(),"conservation");
    Check(h.Board.Concat(h.Seats.SelectMany((p,i)=>h.Visible(i,p.Id))).Distinct().Count()==2*n+h.Board.Count,"deck");
}
Console.WriteLine("PASS 10,000 hands with 2-6 seats and unequal stacks");

string[] villagers = { "Sam", "Sebastian", "Abigail", "Harvey", "Pam", "Shane" };
var table = new PokerTable(2000, 953);
table.Tick(1,villagers);
Check(table.Seats.Count==6 && table.HandNumber==1,"NPC auto start");
Check(table.Join("p:12","Guest") && !table.Join("p:12","Guest"),"reserve");
Check(table.View("p:12").Queue==1 && table.View("p:12").Players.All(p=>p.Hole.Length==0),"waiting privacy");
for (int i=0;i<100 && table.HandNumber==1;i++) table.Tick(3,villagers);
Check(table.HandNumber==2 && table.BuyIn==2000 && !table.Configure(500) && table.Locked, "auto replace NPC and lock");
var view=table.View("p:12");
Check(view.Players.Count(p=>p.Hole.Length==2)==1 && view.Players[view.Find("p:12")].Hole.Length==2,"private");
Check(JsonSerializer.Deserialize<TableView>(JsonSerializer.Serialize(table.View("")))!.Players.All(p=>p.Hole.Length==0), "observer serialization");
var wait = new PokerTable(200, 11);
wait.Tick(1,new[]{"Sam"});
Check(!wait.IsPlaying && wait.Seats.Count==1, "no virtual challenger");
for(int i=0; i<7; i++) wait.Join($"p:{i}", $"Guest{i}");
wait.Tick(1,villagers);
Check(wait.InFarewell && wait.Seats.Count==1,"wait for the last villager to give up the seat");
wait.Tick(2.5,villagers);
Check(wait.View("p:6").Queue==1 && wait.Seats.All(s=>!s.Bot), "human priority");
var snap=wait.View("");
var actor=snap.Players[snap.Actor].Id;
Check(!wait.Play("p:6",1,2,Move.Fold) && wait.Play(actor,1,2,Move.Fold) && !wait.Play(actor,1,2,Move.Fold), "owner + dedupe");
wait.Disconnect(actor);
wait.Tick(5,villagers);
wait.Reconnect(actor);
Check(!wait.IsDisconnected(actor) && wait.IsPresent(actor), "reconnect");
wait.Leave(actor);
for(int i=0;i<30 && wait.HandNumber<2;i++)wait.Tick(31,villagers);
Check(wait.View("p:6").Find("p:6")>=0 && !wait.IsPresent(actor),"timeout and promote");
var bots = new PokerTable(1000,214);
for(int i=0;i<2500 && bots.Seats.Count!=1;i++) bots.Tick(7,villagers,true,true);
Check(bots.HandNumber>1 && bots.Seats.Sum(p=>p.Stack)+
    (bots.IsPlaying?bots.View("").Total:0)==6L*1000,"bots autonomous accounting");
Console.WriteLine($"PASS queue, private views, duplicate requests, reconnect and {bots.HandNumber} AI hands");

// Verify the actual seat transition, including a room where a spectator queues mid-hand.
var rebase = new PokerTable(2000,17);
rebase.Tick(.1, villagers[..3]);
var round = rebase.View("");
var key = round.Players[round.Actor].Id;
Check(rebase.Join("p:8","Alex") && rebase.View("p:8").Find("p:8")==-1, "mid-hand join");
while(rebase.IsPlaying)
{
    var v = rebase.View("");
    Check(rebase.Play(v.Players[v.Actor].Id,v.Hand,v.Plays.Length,Move.Fold),"finish bot hand");
}
var balances = rebase.Seats.ToDictionary(s=>s.Id,s=>s.Stack);
rebase.Tick(7,villagers[..3]);
var converted = rebase.View("p:8");
Check(converted.BuyIn==2000 && converted.Blind==20 && converted.Locked, "100 BB");
Check(converted.Players.All(p=>p.Stack+p.Bet==(p.Id=="p:8"?2000:2*balances[p.Id])), "all seats scale");
rebase.Leave("p:8");
for(int i=0;i<80 && rebase.Locked;i++) rebase.Tick(31,villagers[..3],true,true);
Check(!rebase.Locked && rebase.Configure(1743) && rebase.NextBuy==1800, "unlock after final human");

var replacements = new PokerTable(1000, 55);
var initial = villagers[..2];
replacements.Tick(2,initial);
for (int i=0;i<1000 && replacements.Seats.Count>1;i++)
    replacements.Tick(7,initial,true,true);
Check(replacements.Seats.Count==1 && !replacements.IsPlaying, "paused after bust");
long held = replacements.Seats[0].Stack;
replacements.Tick(10,initial);
Check(replacements.Seats.Single().Stack == held,"busted seat not refilled with fake player");
replacements.Tick(1,villagers[..3]);
Check(replacements.Seats.Any(s=>s.Name==villagers[2]) && replacements.IsPlaying,"real new challenger");
var dropout = new PokerTable(1000, 29);
dropout.Join("p:7","One"); dropout.Join("p:2","Two"); dropout.Tick(1,Array.Empty<string>());
dropout.Disconnect("p:7");
for (int i=0;i<10;i++) dropout.Tick(31,Array.Empty<string>());
Check(!dropout.IsPresent("p:7") && !dropout.IsPlaying,"disconnect timeout releases seat");
Check(typeof(Strategy).GetMethods().All(m=>m.GetParameters().All(p=>p.ParameterType!=typeof(Hand))), "no deal object in decision API");
var showdown = new PokerTable(200,51);
showdown.Join("p:1","A"); showdown.Join("p:2","B"); showdown.Tick(1,Array.Empty<string>());
var snap2 = showdown.View("");
Check(showdown.Play(snap2.Players[snap2.Actor].Id,1,2,Move.AllIn),"all-in before disconnect");
showdown.Disconnect(snap2.Players[snap2.Actor].Id);
snap2=showdown.View("");
Check(showdown.Play(snap2.Players[snap2.Actor].Id,1,3,Move.Call),"live opponent calls");
Check(showdown.View("").Players.All(p=>p.Hole.Length==2 && p.Best.Length==5),"all-in still eligible");
Console.WriteLine("PASS buy-in transitions, lock, real challenger, pause, disconnect and showdown privacy");

var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../src/StardewHoldem.Mod"));
InvitationTests.Run();
WalletTests.Run();
TalkTests.Run();
var loc = Path.Combine(root,"i18n");
Dictionary<string,string> Read(string lang) => JsonSerializer.Deserialize<Dictionary<string,string>>(
    File.ReadAllText(Path.Combine(loc,lang+".json")))!;
var en = Read("default");
var required = TalkTests.Keys().Concat(Enum.GetNames<Street>()).Concat(Enum.GetNames<Move>().Skip(1))
    .Concat(Enum.GetNames<Move>().Skip(3).Select(x=>"bubble."+x))
    .Concat(Enumerable.Range(0,10).Select(x=>"rank"+x)).ToHashSet();
foreach(string source in Directory.GetFiles(root,"*.cs"))
    foreach(Match match in Regex.Matches(File.ReadAllText(source),"\\bT\\(\"([a-zA-Z]+)\"\\)"))
        required.Add(match.Groups[1].Value);
required.UnionWith("inviteMenu spots invite revoke free busy sleeping working moving soon seated invited busted noCandidates full unavailable inviteNow inviteNext atHome indoors outside".Split(' '));
Check(required.IsSubsetOf(en.Keys),"UI keys: "+string.Join(",",required.Except(en.Keys)));
foreach (var lang in new[]{"default","zh","ja","ko","fr","de","es","pt","ru"})
{
    var dict=Read(lang);
    Check(dict.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count()==dict.Count &&
        dict.Count==en.Count && dict.Values.All(x=>!string.IsNullOrWhiteSpace(x)),lang+" keys");
    // Keep optional Japanese breaks out of wide lines, and don't strand punctuation or split words.
    foreach (string speechKey in TalkTests.Keys())
    {
        string text = dict[speechKey];
        var single = StardewHoldem.SpeechLines.Wrap(text,float.MaxValue,s=>s.Length);
        Check(single.Length==1 && single[0]==text.Replace("\n",""),lang+" wide "+speechKey);
        var rows = StardewHoldem.SpeechLines.Wrap(text,5,s=>s.Length);
        Check(rows.Length is 1 or 2 && rows.All(r=>!string.IsNullOrWhiteSpace(r) && !r.Contains('\n')) &&
            string.Concat(rows).Replace(" ","")==single[0].Replace(" ",""),lang+" narrow "+speechKey);
        if (rows.Length==2)
        {
            Check(!"？！，。、?!,.;:…".Contains(rows[1][0]) && !"¿¡（「".Contains(rows[0][^1]),lang+" punctuation "+speechKey);
            if (lang is not ("ja" or "zh"))
                Check(rows[0]+" "+rows[1]==text,lang+" word boundary "+speechKey);
        }
    }
    string Tokens(string val) => string.Join(",",Regex.Matches(val,@"\{\{.+?\}\}").Select(m=>m.Value).OrderBy(x=>x));
    foreach(var item in en) Check(Tokens(dict[item.Key])==Tokens(item.Value),lang+" "+item.Key);
}
Console.WriteLine($"PASS 9 locales × {en.Count} keys, menu coverage and placeholders");
Check(StardewHoldem.SpeechLines.Wrap(Read("ja")["talk.d4b"],8,s=>s.Length)
    .SequenceEqual(new[]{"外れたけど、","ストレートが来た。"}),"Japanese phrase break");
Check(StardewHoldem.SpeechLines.Wrap("Sérieux ?",4,s=>s.Length).Length==1,"French punctuation");
Check(StardewHoldem.SpeechLines.Wrap("Preisschild",5,s=>s.Length).Length==1,"unbroken compound");
Console.WriteLine($"PASS 9 locales x {TalkTests.Keys().Distinct().Count()} speech lines, wide and narrow, punctuation and phrase breaks");
Reference.Run();

// Differential oracle: the simulation evaluator must agree with independent seven-choose-five settlement.
for (int i=0;i<30000;i++)
{
    int[] set = Cards.Shuffle(random)[..(5+i%3)];
    int result = Cards.Best(set);
    if ((result >> 20)==9) result-=1<<20; // UI separates the royal flush
    Check(result==LocalEquity.Strength(set.AsSpan(2),set[0],set[1]),"packed rollout score");
}
var noResponse=Deal(25,100,15);
Step(noResponse,Move.AllIn);
Check(!noResponse.Legal().CanRaise && noResponse.Legal().Call==20,"no one can respond to raise");
var noCover = Deal(100,14,100);
Step(noCover,Move.Raise,25);
Check(!noCover.Legal().CanRaise,"short opponent must not raise above stack");
Step(noCover,Move.Call);
Step(noCover,Move.Fold);
Check(noCover.Pots.Sum(p=>p.Value)==38 && noCover.Refunds[0]==11,"refund isolated from pot");
var checkOdds = new TableView {Actor=0,Legal=new(18,55,20,false),Players=new PlayerView[]{
    new(){Id="a",HandBet=2,Stack=18},new(){Id="b",HandBet=45},new(){Id="c",HandBet=31},new(){Id="d",HandBet=8,Folded=true}
}};
Check(checkOdds.PotOdds() is {Available:68} quote && Math.Abs(quote.Required-18.0/68)<1e-10,"capped call odds with dead money");
checkOdds.Legal=new(0,0,0,false);
Check(checkOdds.PotOdds()==null,"no spectator odds");
Check(Chips.Normalize(1)==200 && Chips.Normalize(299)==200 && Chips.Normalize(300)==400 &&
    Chips.Normalize(1743)==1800 && Chips.Normalize(int.MaxValue)==Chips.MaxBuy,"buy step");
foreach (int buy in Chips.Presets)
{
    var game = new PokerTable(buy, 321);
    game.Join("p:0","A"); game.Join("p:1","B");
    game.Tick(1, Array.Empty<string>());
    var open = game.View("");
    Check(open.Blind*100==buy && open.Plays[0].Paid*200==buy && open.Total==buy/200*3 &&
        open.Players.All(p=>p.Stack+p.Bet==buy),"100 BB, whole chip stacks");
    Check(open.Button==open.Small && open.Big!=open.Button && open.Actor==open.Button,"heads-up markers");
    Check(game.Play(open.Players[open.Actor].Id,open.Hand,open.Plays.Length,Move.Fold),"end current hand");
    Check(game.View("").Seconds==6,"settlement countdown starts");
    game.Tick(2,Array.Empty<string>());
    Check(game.View("").Seconds==4 && game.View("").Phase==Street.Result,"settlement countdown advances");
    game.Tick(4,Array.Empty<string>());
    var rotated=game.View("");
    Check(rotated.Hand==open.Hand+1 && rotated.Small==open.Big && rotated.Button==rotated.Small,"rotate buttons");
}
var pictured = new Options(500,1400,13321,true);
Check(pictured.Target(900,1400,25)==1400 && new Options(0,2,100,true).Target(0,10,25)==3,
    "quarter pot minimum and half up");
Check(pictured.Fraction(900,1400,1,3)==1533 && pictured.Target(900,1400,50)==1850 &&
    new Options(0,2,100,true).Target(0,11,50)==6,"screenshot 1/3 pot and half up");
Check(Chips.Format(12921)==12921L.ToString("N0"),"whole chip display");
Console.WriteLine("PASS whole chips, preset blinds, custom buy-in, pot fractions, markers and next-hand countdown");
var over = new Options(20,50,1000,true);
Check(over.Target(30,80,150)==180 && over.Target(30,80,200)==230,"pot raise includes call");
Check(Value.Share(new[]{2,0},1,new long[]{5,30},new Layer[]{new(5,15),new(30,50)})==50,"short winner does not win side pot");
var contested = new TableView { Hand=1,Phase=Street.Result,Players=new PlayerView[]{new(){Id="p:a",Folded=true}},
    Plays=new Play[]{new(0,Street.Preflop,Move.Small,1,1,0,0,false,false,false,0),
        new(1,Street.Preflop,Move.Big,2,2,0,1,false,false,false,0),
        new(0,Street.Preflop,Move.Fold,1,0,1,3,false,true,false,90)}};
var learner=new Strategy();
learner.Observe(contested);
double learned=learner.Adjustment("p:a","vpip",.31);
learner.Observe(contested);
Check(learned<0 && learner.Adjustment("p:a","vpip",.31)==learned,"single observation");
contested.Hand++;
contested.Plays[2]=contested.Plays[2] with {Temporary=true};
learner.Observe(contested);
Check(learner.Adjustment("p:a","vpip",.31)==learned,"timeouts excluded from profile");
var asyncTable=new PokerTable(1000,245){BackgroundDecisions=true};
var baseline=new PokerTable(1000,245);
asyncTable.Tick(1,villagers); baseline.Tick(1,villagers);
for(int i=0;i<100 && baseline.Seats.Count>1;i++)
{
    int previous=asyncTable.Revision;
    baseline.Tick(8,villagers);
    var watch=System.Diagnostics.Stopwatch.StartNew();
    do
    {
        asyncTable.Tick(8,villagers);
        if (previous==asyncTable.Revision) Thread.Sleep(1);
        Check(watch.Elapsed.TotalSeconds<8,"bounded AI");
    }while(previous==asyncTable.Revision);
    var left=asyncTable.View("");
    var right=baseline.View("");
    Check(left.Plays.SequenceEqual(right.Plays) && left.Board.SequenceEqual(right.Board)
        && left.Players.Select(p=>p.Stack).SequenceEqual(right.Players.Select(p=>p.Stack)),"worker parity");
}
asyncTable.CancelDecision();
Check(asyncTable.Recoveries==0 && baseline.Recoveries==0,"legal strategy");
var canceled=new PokerTable(1000,245){BackgroundDecisions=true};
canceled.Tick(1,villagers);
canceled.CancelDecision();
canceled.Tick(8,villagers);
Check(canceled.Recoveries==1 && canceled.View("").Plays[^1].Temporary,"cancel and recover");
canceled.CancelDecision();
Console.WriteLine("PASS 30,000 differential scores, pot odds, overbets, memory, background AI and cancellation");

// Independent quadratic best-response oracle for the same restricted game as localStrategy.test.ts.
int[] Faces(string text) => text.Split(' ').Select(s=>"cdhs".IndexOf(s[1])*13+"23456789TJQKA".IndexOf(s[0])).ToArray();
var riverHands=LocalEquity.Combinations(Faces("Kh 7h 3h 9s Td"));
var weights=new double[52*52];
foreach(var h in riverHands) weights[h.Key]=h.Prior;
var policy=RiverSolver.Solve(riverHands,20,15,weights,weights,default);
double gain=0,mass=0;
int deals=0;
for(int i=0;i<riverHands.Length;i++)
{
    var a=riverHands[i];
    double betEdge=0,callEdge=0;
    for(int j=0;j<riverHands.Length;j++)
    {
        var b=riverHands[j];
        if(a.A==b.A || a.A==b.B || a.B==b.A || a.B==b.B) continue;
        double w=a.Prior*b.Prior;
        deals++;
        mass+=w;
        double share=a.Score>b.Score?1:a.Score==b.Score?.5:0;
        double called=50*share-15;
        betEdge+=w*(20*(1-policy.Call[j])+called*policy.Call[j]-20*share);
        callEdge+=w*policy.Bet[j]*called;
    }
    gain+=Math.Max(0,betEdge)-policy.Bet[i]*betEdge+Math.Max(0,callEdge)-policy.Call[i]*callEdge;
}
double gap=gain/(mass*20);
Check(deals==1070190 && gap is >=0 and <.01,"river best response");
double divided=LocalEquity.ShowdownShare(Faces("As Ks Qs Js Ts"),Faces("2s 3s"),
    new LocalEquity.Opponent[]{new(1,.5,20),new(1,.5,100)},new Layer[]{new(20,60),new(100,160)},new("split"));
Check(Math.Abs(divided-100.0/220)<1e-10,"split with capped rival");
double Marginal(double pressure)=>LocalEquity.ShowdownShare(Faces("As 7h 4d 6s Ts"),Faces("Kc Th"),
    new LocalEquity.Opponent[]{new(1,pressure,1)},new Layer[]{new(1,2)},new("bet"));
Check(Marginal(1)<Marginal(0),"river lead reprices marginal pair");
var six=new PokerTable(1000,99);
for(int i=0;i<6;i++) six.Join("p:"+i,"Guest");
six.Tick(1,Array.Empty<string>());
var neutral=new Strategy();
foreach(int offset in new[]{3,0})
{
    var v=six.View("");
    v.Actor=(v.Button+offset)%6;
    v.Players[v.Actor].Hole=new[]{10,6};
    v.Legal=new(v.Blind,2*v.Blind,100*v.Blind,true);
    Check(neutral.Decide(v).Move==(offset==0?Move.Raise:Move.Fold),"Q8s by position");
}
while(six.View("").Phase==Street.Preflop)
{
    var v=six.View("");
    string id=v.Players[v.Actor].Id;
    Check(six.Play(id,v.Hand,v.Plays.Length,six.View(id).Legal.Call>0?Move.Call:Move.Check),"reach flop");
}
var blindView=six.View("");
blindView=six.View(blindView.Players[blindView.Actor].Id);
var first=neutral.Decide(blindView);
foreach(var player in blindView.Players.Where((_,i)=>i!=blindView.Actor)) player.Hole=new[]{-999,999};
Check(neutral.Decide(blindView)==first,"decision ignores poisoned rival cards");
Console.WriteLine($"PASS Q8s, private decisions, weighted split, {deals:N0} legal river matchups, gap {gap:P4}");

