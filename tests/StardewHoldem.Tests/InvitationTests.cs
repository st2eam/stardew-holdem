using StardewHoldem.Core;
using System.Text.Json;

internal sealed class InvitationTests : ITableGuests
{
    private readonly HashSet<string> present = new();
    private readonly HashSet<string> scheduled = new();
    public bool HasScheduleChange(string name) => scheduled.Contains(name);
    private readonly List<string> returned = new(), declined = new();
    private readonly PokerTable table;
    private int arrivals, walkers;
    private InvitationTests()
    {
        table = new(1000,456) { Guests = this };
    }

    public Arrival TrySeat(string name)
    {
        arrivals++;
        if (name=="Busy") return Arrival.Unavailable;
        return present.Add(name) ? Arrival.Visitor : Arrival.Local;
    }

    public void Return(string name, bool walk = false)
    {
        if (walk) walkers++;
        Check(present.Remove(name),"return visitor once");
        returned.Add(name);
    }
    public void Declined(string name, bool full) => declined.Add(name);

    private void Tick(bool open=true) => table.Tick(8.5,present.ToArray(),open);
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Invitations: "+message);
    }

    private void Finish()
    {
        for (int i=0;i<12 && table.IsPlaying;i++)
        {
            var v=table.View("");
            var id=v.Players[v.Actor].Id;
            if (!table.Play(id,v.Hand,v.Plays.Length,Move.Fold)) Tick();
        }
        Check(table.View("").Phase==Street.Result,"settlement");
    }

    public static void Run()
    {
        Farewells();
        var host=new InvitationTests();
        var t=host.table;
        t.Join("p:1","Host");
        host.present.Add("Leah");
        host.Tick();
        Check(!t.IsPlaying && t.Seats.Count==1 && t.InvitationSlots==5,"manual fill only");
        Check(t.Invite("Sam") && !t.Invite("Sam") && t.CancelInvite("Sam") && !t.CancelInvite("Sam"),"toggle");
        Check(t.Invite("Sophia"),"invite from another map");
        host.Tick();
        Check(t.IsPlaying && t.Seats.Count==2 && t.IsPresent("n:Sophia") && !t.Invite("Sophia"),"heads up");
        var active=t.View("p:1");
        Check(t.Invite("Busy") && t.Invite("Leah") && t.Invite("Victor"),"queue multiple");
        Check(t.InvitationSlots==1 && host.arrivals==1 && !JsonSerializer.Serialize(t.View("")).Contains("Victor"),
            "no early warp or roster leak");
        var actor=active.Players[active.Actor].Id;
        Check(t.Play(actor,active.Hand,active.Plays.Length,Move.Fold),"invitation doesn't invalidate action");
        Check(t.IsInvited("Victor") && !t.IsPresent("n:Victor"),"no seats during result");
        host.Tick();
        Check(t.HandNumber==2 && t.Seats.Count==4 && !t.IsPresent("n:Busy") && !t.IsInvited("Busy")
            && t.IsPresent("n:Victor") && t.IsPresent("n:Leah"),"revalidate at boundary");
        t.Leave("p:1");
        host.present.Add("Sam");
        host.Finish();
        host.Tick();
        Check(host.walkers==2 && host.returned.Count==2 && t.Seats.Count==2 && t.IsPresent("n:Leah") &&
            t.IsPresent("n:Sam") && t.IsPlaying,"restore visitors and resume local autofill");

        var observer=new InvitationTests();
        t=observer.table;
        Check(t.Invite("Sam") && t.Invite("Victor"),"spectator invites");
        observer.Tick();
        t.Leave("p:1");
        observer.Finish();
        observer.Tick();
        Check(t.Seats.Count==2 && observer.returned.Count==0,"closing spectator menu");
        Check(t.Invite("Pam"),"before closing time");
        observer.Finish();
        observer.Tick(false);
        Check(!t.IsPlaying && t.Seats.Count==0 && observer.returned.Count==2 && !t.IsInvited("Pam"),
            "closing time returns visitors and cancels invitations");

        var full=new InvitationTests();
        t=full.table;
        for(int i=0;i<4;i++) t.Join("p:"+i,"Guest");
        full.Tick();
        Check(t.Invite("A") && t.Invite("B") && !t.Invite("C") && t.InvitationSlots==0,"reserve slots");
        t.Join("p:5","Next");
        full.Finish();
        full.Tick();
        Check(t.IsPresent("p:5") && t.IsPresent("n:A") && !t.IsPresent("n:B") &&
            full.declined.SequenceEqual(new[]{"B"}) && full.arrivals==1,"late player priority");
        Check(!t.Invite("D"),"no NPC replacement");
        t.Join("p:6","Last");
        full.Finish();
        full.Tick();
        Check(full.returned.SequenceEqual(new[]{"A"}) && t.Seats.Count==6,"return displaced visitor");

        var bust=new InvitationTests();
        t=bust.table;
        t.Invite("Sam"); t.Invite("Victor"); bust.Tick();
        for(int i=0;i<100 && bust.returned.Count==0;i++)
        {
            var v=t.View("");
            if (v.Actor < 0) bust.Tick();
            else
            {
                var id=v.Players[v.Actor].Id;
                var move=t.View(id).Legal.CanRaise?Move.AllIn:Move.Call;
                Check(t.Play(id,v.Hand,v.Plays.Length,move),"all in");
            }
        }
        Check(bust.returned.Count==1 && t.IsBusted(bust.returned[0]) && !t.Invite(bust.returned[0]),
            "no rebuy");
        Console.WriteLine("PASS invitations, turn safety, capacity, priorities, eligibility, visitors, closing and busts");
    }

    private static void Farewells()
    {
        string[] names={"Sam","Sebastian","Abigail","Shane","Pam","Harvey"};
        for (int count=1;count<=6;count++)
        {
            var game=new InvitationTests();
            var t=game.table;
            if (count==1) t.Join("p:1","Host");
            foreach (var n in names.Take(count)) Check(t.Invite(n),"setup farewell");
            game.Tick();
            game.Finish();
            var original=t.View("");
            void Advance(double dt) => t.Tick(dt,game.present,false);
            Advance(5.99);
            Check(!t.InFarewell && game.returned.Count==0,"six seconds reserved for result");
            Advance(.01);
            var keys=new HashSet<string>();
            for(int i=0;i<count;i++)
            {
                var v=t.View("");
                var line=v.Remark!;
                Check(v.Farewell && v.Phase==Street.Result && line.Speaker=="n:"+names[i] &&
                    line.Key.StartsWith("bye.Closing.") && keys.Add(line.Key),"closing, original order, distinct lines");
                Check(Math.Abs(line.Seconds-2.5/count)<1e-8 && Math.Abs(v.Seconds-2.5*(count-i)/count)<1e-8,
                    "shared deadline");
                Check(original.Players.Select(p=>(p.Id,p.Net,p.Stack)).SequenceEqual(v.Players.Select(p=>(p.Id,p.Net,p.Stack))) &&
                    game.returned.Count==0 && v.Hand==original.Hand && v.Actor==-1,"keep original seats and payouts");
                var client=JsonSerializer.Deserialize<TableView>(JsonSerializer.Serialize(t.View("p:2")))!;
                Check(client.Farewell && client.Remark==line && client.Players.All(p=>p.Hole.Length==0),"public line only");
                Advance(2.5/count);
            }
            Check(!t.InFarewell && t.Seats.Count==0 && game.returned.Count==count && t.View("").Remark==null,
                "all guests released together at 8.5s");
        }

        var mixed=new InvitationTests();
        var table=mixed.table;
        mixed.present.UnionWith(names);
        mixed.Tick();
        mixed.Finish();
        var bots=table.Seats.ToArray();
        bots[0].Stack=0;
        mixed.scheduled.Add(bots[1].Name);
        mixed.present.Remove(bots[1].Name);
        mixed.present.Remove(bots[2].Name);
        table.Tick(6,mixed.present);
        foreach(var reason in new[]{"Bust","Schedule","Busy"})
        {
            Check(table.View("").Remark!.Key.StartsWith($"bye.{reason}."),"mixed reason "+reason);
            table.Tick(2.5/3,mixed.present);
        }
        Check(table.IsBusted(bots[0].Name) && table.HandNumber==2 && table.Seats.Count==3,"commit after mixed departures");

        var queue=new InvitationTests();
        var q=queue.table;
        queue.present.UnionWith(names);
        queue.Tick();
        queue.Finish();
        q.Join("p:1","Next");
        q.Tick(6,queue.present);
        Check(q.View("").Remark is {Key:"bye.Seat.4",Speaker:"n:Shane"} && q.View("p:1").Queue==1,
            "last seat, voice and queue retained");
        q.Leave("p:1");
        q.Tick(.1,queue.present);
        Check(!q.InFarewell && q.IsPresent("n:Shane") && !q.Locked && q.HandNumber==2,"cancel saves seat");
        queue.Finish();
        q.Join("p:2","Next");
        q.Tick(6,queue.present);
        Check(q.View("").Remark!.Key!="bye.Seat.4","avoid repeating prior line");
        q.Join("p:3","Later");
        q.Tick(.2,queue.present);
        q.Tick(1.2,queue.present);
        Check(q.View("").Remark!.Speaker==q.Seats[4].Id,"new departure shares remaining time");
        q.Tick(1.1,queue.present);
        Check(q.Locked && q.HandNumber==3 && q.Seats.Count==6 && !q.InFarewell,"no extra delay");

        var guests=new InvitationTests();
        var g=guests.table;
        g.Join("p:1","Host");
        g.Invite("Sam");
        guests.Tick();
        guests.Finish();
        g.Leave("p:1");
        g.Tick(6.5,guests.present);
        Check(g.View("").Remark is {Key:"bye.Return.1",Seconds:2} && guests.returned.Count==0,"visitor says goodbye");
        g.Join("p:2","Replacement");
        g.Tick(.1,guests.present);
        Check(g.IsPresent("n:Sam") && guests.returned.Count==0 && !g.InFarewell,"human replacement keeps visitor");
        guests.Finish();
        g.Tick(6,guests.present,false);
        g.Close(); g.Close();
        Check(!g.InFarewell && g.View("").Remark==null && guests.returned.Count==1,"day end clears once");
        Console.WriteLine("PASS six departure reasons, 1–6 speakers, exact deadline, cancellations, rejoin and forced cleanup");
    }
}
