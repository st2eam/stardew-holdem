using System.Text.Json;
using StardewHoldem.Core;

internal static class TalkTests
{
    private static void Check(bool ok,string why)
    {
        if (!ok) throw new Exception("Table talk: "+why);
    }

    public static IEnumerable<string> Keys()
    {
        foreach (var reason in Enum.GetValues<DepartureReason>())
        {
            for(int i=1;i<=8;i++) yield return $"bye.{reason}.{i}";
            for(int i=1;i<=6;i++) yield return $"bye.{reason}.short{i}";
        }
        foreach (var (letter,n) in new[]{("s",15),("p",15),("c",16),("x",8),("w",1)})
            for (int i=1;i<=n;i++) yield return $"talk.{letter}{i}";
        for (int i=1;i<=17;i++)
        {
            yield return TableTalk.Opening(i);
            yield return $"talk.d{i}b";
            if (TableTalk.ThreeLines(i)) yield return $"talk.d{i}c";
        }
    }

    private static Play Act(int seat,Move move,Street street=Street.River) =>
        new(seat,street,move,200,move==Move.Fold?0:200,move==Move.Call?200:0,200,true,true,false,100);

    private static TableView Deal() => new()
    {
        Hand=1, Phase=Street.River, Blind=10, BuyIn=1000, Button=0,
        Players=new[]{new PlayerView{Id="n:Harvey",Name="Harvey",Stack=800},new PlayerView{Id="n:Sam",Name="Sam",Stack=800}},
        Board=new[]{0,1,3,18,25},
        Plays=new[]{Act(0,Move.Small,Street.Preflop),Act(1,Move.Big,Street.Preflop),Act(0,Move.Bet)}
    };

    private static int Sample(string name, ReadStrength strength)
    {
        var v=Deal();
        v.Players[0].Name=name;
        v.Players[0].Id="n:"+name;
        int score=0;
        for(int i=0;i<2500;i++)
        {
            var t=new TableTalk(new Random(i));
            t.Advance(v,strength,false);
            if (t.Current?.Key.StartsWith("talk.s")==true) score++;
        }
        return score;
    }

    private static void ContextAndTiming()
    {
        var v=Deal();
        var seen=new HashSet<string>();
        void Sample(TableView table, bool late)
        {
            for (int i=0;i<350;i++)
            {
                var talk=new TableTalk(new Random(i));
                talk.Advance(table,ReadStrength.Ordinary,late);
                if (talk.Current is {} line) seen.Add(line.Key);
            }
        }
        v.Plays[^1]=Act(0,Move.Raise,Street.Preflop);
        Sample(v,false);
        Check(seen.Contains("talk.x7") && !seen.Contains("talk.s3"),"opening on the button");
        seen.Clear();
        v.Plays=v.Plays[..2].Concat(new[]{Act(0,Move.Check),Act(1,Move.Bet),Act(0,Move.Raise) with{Price=100}}).ToArray();
        Sample(v,true);
        Check(seen.Contains("talk.s12") && seen.Contains("talk.s3") && !seen.Contains("talk.x7"),"late check-raise");
        seen.Clear();
        v.Plays[2]=Act(0,Move.Check,Street.Turn);
        v.Phase=Street.Turn;
        v.Plays[3]=Act(1,Move.Bet,Street.Turn);
        v.Plays[4]=Act(0,Move.Call,Street.Turn);
        Sample(v,false);
        Check(!seen.Contains("talk.c16"),"no demand to see cards on an ordinary turn call");
        v.Phase=Street.Result;
        Sample(v,false);
        Check(seen.Contains("talk.c16"),"call ending in a showdown");
        seen.Clear();
        v.Phase=Street.River;
        v.Plays[3]=Act(1,Move.Bet);
        v.Plays[4]=Act(0,Move.AllIn) with{Price=200};
        Sample(v,false);
        Check(seen.Contains("talk.c10") && seen.Contains("talk.c16") && !seen.Contains("talk.s12") && !seen.Contains("talk.p11"),"river all-in call");
        v.Plays[4]=v.Plays[4] with{Temporary=true};
        seen.Clear();
        Sample(v,false);
        Check(seen.Count==0,"no fallback banter");

        var a=v.Players[0];
        var b=v.Players[1];
        v.Phase=Street.Result;
        v.Plays=v.Plays[..4];
        v.Plays=v.Plays.Append(Act(0,Move.Call)).ToArray();
        a.Hole=new[]{12,38};a.Best=new[]{12,38,25,18,3};a.Net=200;
        b.Hole=new[]{6,19};b.Best=new[]{6,19,25,18,3};b.Net=-200;
        v.Pots=new[]{new Pot(400,new[]{0},3)};
        bool found=false;
        for(int i=0;i<100;i++)
        {
            var t=new TableTalk(new Random(i));
            t.Advance(v,ReadStrength.Ordinary,false);
            if(t.Current?.Key!="talk.d3a")continue;
            Check(t.Current.Speaker==b.Id && t.Tick(3) && t.Current?.Speaker==a.Id && t.Current.Key=="talk.d3b","public aces");
            Check(t.Current!.Seconds<2.31 && !t.Tick(3) && t.Current==null,"no replay or overrun");
            found=true;
            break;
        }
        Check(found,"eligible pair");
        v.Plays=v.Plays.Take(2).Append(Act(1,Move.Check)).ToArray();
        seen.Clear();
        Sample(v,false);
        Check(!seen.Any(k=>k.StartsWith("talk.d")),"no matchup");
    }

    public static void Run()
    {
        ContextAndTiming();
        var keys=Keys().ToHashSet();
        Check(keys.Count==177,"localized repertoire");
        var v=Deal();
        var t=new TableTalk(new Random(42));
        var seen=new Queue<string>();
        var samples=new HashSet<string>();
        int number=0;
        for (int k=1;k<=300;k++)
        {
            t.Clear();
            v.Hand=k;
            t.Advance(v,ReadStrength.Light,false);
            if (t.Current is not { } msg) continue;
            Check(msg.Number>number && keys.Contains(msg.Key) && !seen.Contains(msg.Key),"serial or repetition");
            Check(msg.Key!="talk.s3" && msg.Key!="talk.s12" && msg.Key!="talk.x7","public context");
            samples.Add(msg.Key);
            number=msg.Number;
            seen.Enqueue(msg.Key);
            if (seen.Count>8) seen.Dequeue();
            t.Tick(1.5);
            t.Advance(v,ReadStrength.Strong,false);
            Check(t.Current?.Number==number && t.Current.Seconds<1,"overlap");
            Check(!t.Tick(1) && t.Current==null,"silent expiry");
        }
        Check(samples.Count>=16,"variety");
        var modest=Sample("Harvey",ReadStrength.Strong);
        var light=Sample("Harvey",ReadStrength.Light);
        Check(modest>light+350 && light>0,"modest tell isn't absolute");
        Check(Sample("Sebastian",ReadStrength.Strong)+350<Sample("Sebastian",ReadStrength.Light),"reverse tell");
        Check(TableTalk.Personality("Sophia")==TableTalk.Personality(new string("Sophia".ToCharArray())),"custom NPC");
        v=Deal();
        var active=new TableTalk(new Random(771));
        for(int i=0;i<12;i++){active.Advance(v,ReadStrength.Light,false);active.Tick(3);}
        active.Advance(v,ReadStrength.Strong,false);
        Check(active.Current==null,"ordinary line budget");
        v.Players[0].Id="p:3";
        for(int i=0;i<100;i++)
        {
            active.Clear();active.Advance(v,ReadStrength.Strong,true);
            Check(active.Current==null,"never speak for a player");
        }

        v=Deal();
        v.Plays=v.Plays.Append(Act(1,Move.Fold)).ToArray();
        v.Phase=Street.Result;
        v.Pots=new[]{new Pot(400,new[]{0},-1)};
        var winner=v.Players[0];var loser=v.Players[1];
        winner.Net=200; loser.Net=-200;loser.Folded=true;
        int duos=0;
        for(int i=0;i<900;i++)
        {
            var conversation=new TableTalk(new Random(i));
            conversation.Advance(v,ReadStrength.Light,false);
            if (conversation.Current is not {} a || !a.Key.StartsWith("talk.d")) continue;
            duos++;
            Check(a.Key is "talk.d5a" or "talk.d9a" or "talk.d11a" or "talk.d14a","no reveal on folds");
            Check(a.Speaker==loser.Id && conversation.Tick(a.Seconds+.001) && conversation.Current?.Speaker==winner.Id,
                "responding opponent");
            conversation.Tick(6-a.Seconds);
            Check(conversation.Current==null,"must fit six seconds");
        }
        Check(duos>=250&&duos<=355,"one in three");
        loser.Id="p:2";
        for(int i=0;i<60;i++){
            t.Clear();t.Advance(v,ReadStrength.Light,false);
            Check(t.Current?.Key.StartsWith("talk.d")!=true,"no scripted farmer response");
        }

        loser.Id="n:Sam"; loser.Folded=false;
        winner.Hole=new[]{12,38};loser.Hole=new[]{6,19};
        winner.Best=new[]{12,38,25,18,3};loser.Best=new[]{6,19,25,18,3};
        v.Pots=new[]{new Pot(400,new[]{0},3)};
        v.Plays[^1]=Act(1,Move.Call);
        Check(TableTalk.Scenarios(v,winner,loser,false).SequenceEqual(new[]{3}),"ace kicker");
        winner.Hole=new[]{7,20};
        Check(!TableTalk.Scenarios(v,winner,loser,false).Contains(3),"not aces");
        v.Pots[0]=new Pot(400,new[]{0},7);
        Check(TableTalk.Scenarios(v,winner,loser,false).Contains(6),"quads");
        v.Pots[0]=new Pot(400,new[]{0},4);
        winner.Hole=new[]{2,17};v.Board=new[]{0,1,3,22,35};
        Check(TableTalk.Scenarios(v,winner,loser,false).Contains(4),"missed flush, made straight");
        // A straight on the board alone isn't evidence of a missed flush.
        winner.Hole=new[]{15,38};
        Check(!TableTalk.Scenarios(v,winner,loser,false).Contains(4),"no false draw");

        // Use actual seven-card scores for the two high-card jokes and a full house on board.
        int[] Stories(int[] board,int[] a,int[] b,bool caught=false)
        {
            v.Board=board;
            winner.Hole=a; loser.Hole=b;
            winner.Best=new int[5];loser.Best=new int[5];
            int high=Cards.Best(a.Concat(board).ToArray(),winner.Best);
            int low=Cards.Best(b.Concat(board).ToArray(),loser.Best);
            Check(high>low,"fixture winner");
            v.Pots[0]=new Pot(400,new[]{0},high>>20);
            return TableTalk.Scenarios(v,winner,loser,caught);
        }
        var lowBoard=new[]{0,14,28,44,6}; // 2 3 4 7 8
        Check(Stories(lowBoard,new[]{20,30},new[]{46,29}).Contains(13),"nine high");
        Check(Stories(lowBoard,new[]{21,30},new[]{20,29}).Contains(17),"ten high");
        Check(!Stories(lowBoard,new[]{21,30},new[]{20,29},true).Contains(17),"don't reverse the caller");
        Check(Stories(new[]{6,19,32,7,20},new[]{33,13},new[]{12,25}).Contains(16),"bigger boat");
        Check(!Stories(new[]{0,14,29,46,38},new[]{12,21},new[]{6,19}).Contains(1),"no invented boat");
        v.Pots[0]=new Pot(400,new[]{0,1},4);
        for(int i=0;i<100;i++)
        {
            t.Clear();t.Advance(v,ReadStrength.Strong,false);
            Check(t.Current?.Key.StartsWith("talk.d")!=true,"split pot");
        }

        var table=new PokerTable(1000,42);
        string[] villagers={"Sam","Sophia","Pam","Shane"};
        int observed=0;
        for(int i=0;i<300;i++)
        {
            table.Tick(.75,villagers);
            var spectator=table.View("");
            var client=table.View("p:2");
            Check(spectator.Remark==client.Remark,"same line for every recipient");
            if(spectator.Remark is not {} line) continue;
            observed++;
            Check(keys.Contains(line.Key)&&line.Speaker.StartsWith("n:")&&client.Find(line.Speaker)>=0,"localized speaker");
            var json=JsonSerializer.Serialize(spectator);
            var copy=JsonSerializer.Deserialize<TableView>(json)!;
            Check(copy.Remark==line && (copy.Phase==Street.Result||copy.Players.All(s=>s.Hole.Length==0)),"private cards");
            using var doc=JsonDocument.Parse(json);
            Check(doc.RootElement.GetProperty("Remark").EnumerateObject().Select(x=>x.Name).ToHashSet()
                .SetEquals(new[]{"Number","Speaker","Key","Seconds"}),"no private classification or future lines");
        }
        Check(observed>5,"real speech");
        table.Close();
        Check(table.View("").Remark==null,"table reset");
        Console.WriteLine($"PASS table talk: {keys.Count} keys, {duos}/900 exchanges, Harvey strong/light {modest}/{light}, reverse tell, cooldown and privacy");
    }
}
