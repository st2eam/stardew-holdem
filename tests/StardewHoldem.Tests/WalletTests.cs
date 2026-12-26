using StardewHoldem.Core;
using System.Text.Json;

internal sealed class WalletTests : IChipWallet
{
    private long balance;
    private int credits;
    private WalletTests(int gold) => balance = gold;
    public bool TrySpend(int gold)
    {
        if (gold <= 0 || balance < gold) return false;
        balance -= gold;
        return true;
    }
    public void Credit(long gold) { credits++; balance += gold; }

    private static void Check(bool ok,string message)
    {
        if (!ok) throw new Exception("Gold: "+message);
    }

    public static void Run()
    {
        var t=new PokerTable(1000,102);
        var a=new WalletTests(5500);
        var b=new WalletTests(1999);
        var empty=Array.Empty<string>();
        bool Buy(string id,WalletTests wallet,int amount=2000,bool host=false) =>
            t.Purchase(id,id,amount,t.View(id).OfferId,host,wallet);
        const string host="p:1", guest="p:2";
        var original=t.View(host).OfferId;
        Check(t.View("").OfferId==Guid.Empty && t.View("n:Sam").OfferId==Guid.Empty &&
              !JsonSerializer.Serialize(t.View(guest)).Contains(original.ToString()),"private offers");
        Check(!t.Purchase(guest,guest,1000,original,false,a) && !Buy(guest,a) &&
            !Buy(host,a,0,true) && !Buy(host,a,1001,true) && !Buy(host,a,5600,true) &&
            a.balance==5500 && t.NextBuy==1000 && t.CanConfigure,"reject invalid/foreign purchase");
        var token=t.View(host).OfferId;
        Check(t.Purchase(host,host,2000,token,true,a) && !Buy(host,a) && a.balance==3500,"one debit");
        Check(!t.Configure(1000) && !Buy(guest,b) && b.balance==1999 && t.NextBuy==2000,"pending price");
        t.Leave(host); t.Leave(host);
        Check(a.balance==5500 && a.credits==1 && !t.Purchase(host,host,2000,token,true,a),"cancel/replay");
        Check(Buy(guest,a) && !Buy(host,a,1000,true),"guest first locks price");
        t.Disconnect(guest); t.Disconnect(guest);
        Check(a.balance==5500 && !t.HasWaiters,"pending disconnect");
        Check(Buy(host,a) && Buy(guest,a) && !Buy("p:3",a) && a.balance==1500,"shared funds serialized");
        t.Tick(1,empty);
        var v=t.View("");
        Check(v.Blind==20 && t.Play(v.Players[v.Actor].Id,v.Hand,v.Plays.Length,Move.Fold),"settlement");
        t.Leave(host); t.Leave(guest); t.Tick(7,empty); t.Close(); t.Close();
        Check(a.balance==5500 && a.credits==4,"shared wallet settlement exactly once");

        t=new PokerTable(1000,103);
        Check(Buy(host,a,1000,true) && Buy(guest,b,1000),"separate wallets");
        t.Tick(1,empty);
        v=t.View("");
        Check(t.Play(v.Players[v.Actor].Id,v.Hand,v.Plays.Length,Move.Fold),"fold");
        long net=t.View(host).Players[0].Net;
        t.Close(); t.Close();
        Check(Math.Abs(net)==5 && a.balance==5500+net && b.balance==1999-net,"result cashout by stack");
        long prev=a.balance;
        t=new PokerTable(1000,104);
        Check(Buy(host,a,1000) && Buy(guest,b,1000),"rebuy");
        t.Tick(1,empty);
        Check(Buy("p:3",a,1000),"queued");
        t.Close();
        Check(a.balance==prev && a.balance+b.balance==7499,"interrupted hand incl blinds plus queue");

        t=new PokerTable(1000,105);
        Check(Buy(host,a,1000),"lone seat");
        t.Tick(1,empty); t.Disconnect(host); t.Tick(29,empty);
        Check(a.balance==prev-1000,"disconnect grace");
        t.Reconnect(host); t.Tick(10,empty);
        Check(!Buy(host,a,1000) && a.balance==prev-1000,"reconnect");
        t.Disconnect(host); t.Tick(31,empty);
        Check(a.balance==prev,"timeout");
        Check(Buy(guest,b,1000),"before closing");
        t.Tick(1,empty); t.Tick(1,empty,false);
        Check(!t.Locked && a.balance+b.balance==7499,"closing");

        t=new PokerTable(1000,106);
        string[] villagers={"Sam","Pam","Harvey","Lewis","Gus","Shane"};
        t.Tick(1,villagers);
        while(t.IsPlaying)
        {
            v=t.View("");
            Check(t.Play(v.Players[v.Actor].Id,v.Hand,v.Plays.Length,Move.Fold),"bot fold");
        }
        int credits=a.credits;
        Check(Buy(host,a,1000),"paid waiter");
        t.Tick(6,villagers);
        Check(t.InFarewell && a.balance==prev-1000 && a.credits==credits,"hold receipt until transition");
        t.Leave(host);
        t.Tick(.1,villagers);
        t.Close();
        Check(a.balance==prev && a.credits==credits+1,"cancellation during farewell refunded once");
        Console.WriteLine("PASS gold purchases, shared and separate wallets, stale messages, refunds, cash-out and day end");
    }
}
