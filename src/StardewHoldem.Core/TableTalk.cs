namespace StardewHoldem.Core;

// Only the currently audible line crosses the wire. No future punchlines or decision metadata.
public sealed record TableRemark(int Number, string Speaker, string Key, double Seconds);

internal sealed class TableTalk
{
    internal enum Voice { Playful, Contrary, Daring, Pushy, Bold, Modest, Friendly, Formal }
    private readonly Random random;
    private readonly Queue<string> recent = new();
    private readonly Queue<(string Id,string Key)> replies = new();
    private int serial, spoken;
    private double lineDuration;
    public TableRemark? Current { get; private set; }

    public TableTalk(Random random) => this.random = random;

    private readonly Dictionary<string,string> lastFarewell = new();
    private string? lastGoodbyeKey;

    internal void Farewell(Seat seat, DepartureReason reason, double duration, bool brief, HashSet<string> used)
    {
        // Long lines follow Voice order. Six short variants keep even a full
        // table's closing round distinct, with no client-side random choices.
        int count = brief ? 6 : 8;
        string prefix = $"bye.{reason}." + (brief ? "short" : "");
        string preferred = prefix + ((int)Personality(seat.Name) % count + 1);
        string? previous = lastFarewell.GetValueOrDefault(seat.Id);
        string key = preferred;
        if (key == previous || key == lastGoodbyeKey || used.Contains(key))
        {
            var options = Enumerable.Range(1,count).Select(i => prefix+i).Where(k => !used.Contains(k)).ToList();
            if (options.Count>1 && lastGoodbyeKey != null) options.Remove(lastGoodbyeKey);
            if (options.Count>1 && previous != null) options.Remove(previous);
            key = options[random.Next(options.Count)];
        }
        lastFarewell[seat.Id] = key;
        lastGoodbyeKey = key;
        used.Add(key);
        Current = new(++serial,seat.Id,key,duration);
    }

    internal void LimitLine(double seconds)
    {
        if (Current is { } line && line.Seconds > seconds) Current = line with { Seconds = seconds };
    }

    public void Clear()
    {
        Current = null;
        spoken = 0;
        replies.Clear();
    }

    public bool Tick(double dt)
    {
        if (Current is not { } line) return false;
        int previous = line.Number;
        double left = line.Seconds - dt;
        while (left <= 0 && replies.TryDequeue(out var next))
        {
            left += lineDuration;
            line = new(++serial,next.Id,next.Key,left);
        }
        Current = left <= 0 ? null : line with { Seconds = left };
        // Screens expire the line locally. Only an actual reply needs an extra broadcast.
        return Current != null && Current.Number != previous;
    }

    internal static Voice Personality(string name)
    {
        // Use the internal name, independent of locale and process hash randomization.
        uint stable = 0;
        foreach (char c in name) stable = unchecked(stable * 31 + c);
        return name switch
        {
            "Sam" => Voice.Playful, "Sebastian" => Voice.Contrary,
            "Abigail" => Voice.Daring, "Shane" => Voice.Pushy,
            "Pam" => Voice.Bold, "Harvey" => Voice.Modest,
            "Gus" => Voice.Friendly, "Lewis" => Voice.Formal,
            _ => (Voice)(stable % 8)
        };
    }

    private void Start(double duration, params (string Id,string Key)[] lines)
    {
        replies.Clear();
        lineDuration = duration;
        Current = new(++serial,lines[0].Id,lines[0].Key,duration);
        foreach (var line in lines)
        {
            recent.Enqueue(line.Key);
            if (recent.Count > 8) recent.Dequeue();
        }
        foreach (var line in lines.Skip(1)) replies.Enqueue(line);
    }

    // s = soft sell, p = pressure, c = bluff catch, x = table chatter, w = winner, d = dialogue.
    // Lines are gated by public context. Strength affects only relative weights, never eligibility.
    internal static int Weight(string key,Voice voice,ReadStrength strength)
    {
        bool favorite = key switch
        {
            "s1" or "s15" or "x2" => voice == Voice.Bold,
            "s2" or "s4" or "s5" => voice == Voice.Modest,
            "s10" or "x3" => voice == Voice.Friendly,
            "p1" or "p11" or "p15" => voice == Voice.Pushy,
            "p3" or "c13" or "p14" => voice == Voice.Contrary,
            "p6" or "p8" or "s11" => voice == Voice.Playful,
            "c1" or "c11" or "s12" => voice == Voice.Daring,
            "p7" or "p12" or "s9" or "c7" => voice == Voice.Formal,
            _ => false
        };
        int weight = key is "s1" or "s2" or "s3" or "s9" or "s12" or "p1" or "p2" or "c1" or "c7" or "c10" ? 3 : 2;
        if (favorite) weight *= 2;
        bool strong = strength == ReadStrength.Strong;
        bool light = strength is ReadStrength.Light or ReadStrength.Draw;
        if (voice == Voice.Contrary) (strong,light) = (light,strong);
        if (strong && key[0]=='s' || light && key[0]=='p' ||
            strength == ReadStrength.Light && key[0]=='c') weight *= 2;
        return weight;
    }

    public void Advance(TableView v,ReadStrength strength,bool late)
    {
        bool result = v.Phase == Street.Result;
        if (v.Plays.Length <= 2) return;
        var a = v.Plays[^1];
        var p = v.Players[a.Index];
        if (result && TryExchange(v)) return;
        if (Current != null) return;
        if (result && v.Total >= 10*v.Blind && v.Pots.Length == 1 &&
            v.Pots[0].Winners.Length == 1 && v.Players[v.Pots[0].Winners[0]] is var winner &&
            Bot(winner) && winner.Net > 0 && !recent.Contains("talk.w1") && random.Next(2)==0)
        {
            Start(2.4,(winner.Id,"talk.w1"));
            return;
        }
        if (spoken >= 2 || !Bot(p) || a.Temporary) return;
        int chance = a.Move switch
        {
            Move.Fold => 32, Move.Check => 48, Move.AllIn => 100,
            Move.Call => a.Street == Street.River ? 98 : 76, _ => 92
        };
        // Save some of the two-line budget for later streets. A busy six-handed
        // preflop otherwise uses both slots before a bluff-catcher can ever speak.
        if (spoken==1 && !result && a.Move!=Move.AllIn)
            chance = a.Street switch
            {
                Street.Preflop => a.Aggressive ? chance/3 : chance/12,
                Street.Flop => chance/6,
                Street.Turn => chance/4,
                Street.River when a.Move==Move.Check => chance/4,
                _ => chance
            };
        if (random.Next(100) >= chance) return;
        var voice = Personality(p.Name);
        var options = new List<(string Key,int Weight)>();
        void Add(string keys,int boost=1)
        {
            foreach (string key in keys.Split(' '))
                if (!recent.Contains("talk."+key))
                    options.Add(("talk."+key,boost*Weight(key,voice,strength)));
        }
        var prior = v.Plays.Skip(2).SkipLast(1).ToArray();
        bool afterCheck = prior.Any(x => x.Index == a.Index && x.Street == a.Street && x.Move == Move.Check);
        bool headsUp = v.Players.Count(x => !x.Folded) <= 2;
        bool steal = a.Street==Street.Preflop && prior.All(x=>x.Move==Move.Fold)
            && (a.Index==v.Small || a.Index==v.Button || (a.Index+1)%v.Players.Length==v.Button);
        if (a.Move == Move.Check) Add("x1 x2 x3 s4");
        else if (a.Move == Move.Fold) Add("x4 x5 x6");
        else if (a.Called)
        {
            Add("s2 s5 s11 s13 c1 c2 c3 c5 c6 c9 c11");
            if (prior.Any(x => x.Index==a.Index && x.Called)) Add("c15",3);
            if (a.Street >= Street.Flop || prior.Count(x=>x.Aggressive)>1) Add("c7",4);
            if (a.Street >= Street.Turn) Add("s9 c4 c8 c12 c13",2);
            if (a.Street == Street.River) Add("c14",5);
            if (a.Street == Street.River || result)
            {
                Add("c10",10);
                Add("c16",5);
            }
        }
        else if (a.Aggressive)
        {
            Add("s1 s2 s4 s5 s6 s8 s10 s11 s13 s15 p1 p2 p3 p4 p6 p7 p8 p10 p12 p13 p14 p15");
            if (steal) Add("p5 x7",6);
            if (a.Size>=.8 || a.Move==Move.AllIn) Add("p11 x8",4);
            if (a.Street>=Street.Flop && v.Board.Take(a.Street==Street.Flop?3:a.Street==Street.Turn?4:5)
                .GroupBy(c=>c/13).Any(g=>g.Count()>=3)) Add("s7",5);
            if (!result && p.Stack + p.HandBet > v.BuyIn) Add("s14");
            if (headsUp && a.Street>=Street.Turn) Add("p9");
        }
        if (afterCheck && a.Price>0) Add("s12",9);
        if (late) Add("s3",5);
        if (options.Count==0) return;
        int pick = random.Next(options.Sum(x=>x.Weight));
        foreach (var option in options)
        {
            pick -= option.Weight;
            if (pick >= 0) continue;
            Start(2.4,(p.Id,option.Key));
            spoken++;
            break;
        }
    }

    private static bool Bot(PlayerView p) => p.Id.StartsWith("n:",StringComparison.Ordinal);

    // Result dialogue uses the spectator snapshot only. A fold never unlocks a reveal.
    private bool TryExchange(TableView v)
    {
        if (v.Pots.Length != 1 || v.Pots[0].Winners.Length != 1 || random.Next(3)!=0) return false;
        int win = v.Pots[0].Winners[0];
        var w = v.Players[win];
        if (!Bot(w) || w.Net<=0) return false;
        bool shown = v.Pots[0].Category>=0;
        var history = v.Plays.Skip(2).ToArray();
        int other = -1;
        bool caught = false;
        // Work backwards to the last bet and actual response involving the winner.
        for (int i=history.Length-1;i>0;i--)
        {
            var response = history[i];
            if (response.Temporary || (shown ? !response.Called : response.Move!=Move.Fold)) continue;
            var bet = history.Take(i).LastOrDefault(x=>x.Street==response.Street && x.Aggressive);
            if (bet==null || bet.Temporary || (bet.Index!=win && response.Index!=win)) continue;
            int opponent = bet.Index==win ? response.Index : bet.Index;
            if (opponent==win || !Bot(v.Players[opponent]) || v.Players[opponent].Folded==shown) continue;
            other = opponent;
            caught = response.Index==win;
            break;
        }
        if (other<0) return false;
        var l = v.Players[other];
        if (l.Net>=0 || (shown && (w.Hole.Length!=2 || l.Hole.Length!=2 || w.Best.Length!=5 || l.Best.Length!=5))) return false;
        var choices = Scenarios(v,w,l,caught)
            .Where(id=>!recent.Contains(Opening(id)) && !recent.Contains($"talk.d{id}b")
                && !recent.Contains($"talk.d{id}c")).ToArray();
        if (choices.Length==0) return false;
        int story = choices[random.Next(choices.Length)];
        bool winnerFirst = story is 6 or 8 or 12 or 13 or 16;
        string first = winnerFirst ? w.Id : l.Id;
        string second = winnerFirst ? l.Id : w.Id;
        string prefix = $"talk.d{story}";
        if (ThreeLines(story))
            Start(1.93,(first,Opening(story)),(second,prefix+"b"),(first,prefix+"c"));
        else Start(2.65,(first,prefix+"a"),(second,prefix+"b"));
        return true;
    }

    internal static string Opening(int id) => id==12 ? "talk.s1" : $"talk.d{id}a";
    internal static bool ThreeLines(int story) => story is 5 or 7 or 9 or 12 or 17;

    internal static int[] Scenarios(TableView v,PlayerView winner,PlayerView loser,bool caught)
    {
        int rank = v.Pots[0].Category;
        if (rank<0) return new[]{5,9,11,14};
        var stories = new List<int>();
        if (rank==6) stories.Add(1);
        if (winner.Hole.All(c=>Cards.Rank(c)==14)) stories.Add(3);
        if (rank==7) stories.Add(6);
        if (rank==4 && winner.Hole.Concat(v.Board.Take(4)).GroupBy(c=>c/13).Any(g=>g.Count()==4))
            stories.Add(4);
        if (rank==0 && (Cards.Best(loser.Best)>>20)==0)
        {
            stories.Add(10);
            int high = winner.Best.Max(Cards.Rank);
            if (high==9) stories.Add(13);
            if (high==10 && !caught) stories.Add(17);
        }
        if (rank==6 && (Cards.Best(v.Board)>>20)==6 && Cards.Best(winner.Best)>Cards.Best(v.Board)) stories.Add(16);
        if (rank>=1 && (Cards.Best(winner.Hole.Concat(v.Board.Take(4)).ToArray())>>20)==0 &&
            v.Plays.Any(a=>a.Aggressive && a.Street is Street.Flop or Street.Turn && v.Players[a.Index]==winner)) stories.Add(7);
        if (loser.Stack==0) stories.Add(12);
        if (stories.Count==0) return caught ? new[]{2,8,15} : new[]{8,15};
        return stories.ToArray();
    }
}

