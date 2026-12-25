using StardewHoldem.Core;
using System.Text.Json;

internal sealed class InvitationTests : ITableGuests
{
    private readonly HashSet<string> present = new();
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

    private void Tick(bool open=true) => table.Tick(8,present.ToArray(),open);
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
}
