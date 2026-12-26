using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewHoldem.Core;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using static StardewHoldem.Core.Chips;

namespace StardewHoldem;

internal sealed partial class TableMenu
{
    private Guid submittedOffer;
    private int lastDefault;
    private bool fractional, cancelling;

    private void Lobby(SpriteBatch b,TableView v)
    {
        if (cancelling)
        {
            cancelling=false; buying=true; lastDefault=0; ClearInput();
        }
        int price = v.Locked ? v.BuyIn : v.NextBuy;
        if(Game1.timeOfDay>=2500) { Text(b,T("closed"),560,635,890,Paper); return; }
        if(!buying)
        {
            Text(b,T("watch")+"    "+v.Players.Length+"/6    "+T("buy")+"  "+Format(price)+" G",560,580,950,Gold);
            Button(b,T("join"),368,620,384,75,()=>
            {
                buying=true; lastDefault=0; submittedOffer=Guid.Empty; ClearInput();
            },true);
            return;
        }
        bool custom=Context.IsMainPlayer && v.CanConfigure;
        if(lastDefault!=price || !custom)
        {
            lastDefault=price;
            input=price.ToString();
            edit=fractional=false;
        }
        if (custom)
        {
            for(int i=0;i<Presets.Length;i++)
            {
                int buy=Presets[i];
                Button(b,$"{buy/200:N0} / {buy/100:N0}",38+i*210,551,201,45,
                    ()=>{input=buy.ToString();edit=fractional=false;},selected:input==buy.ToString());
            }
        }
        else Text(b,T("buy")+"   "+Format(price)+"    /    "+Format(price/200)+" / "+Format(BigBlind(price)),560,572,960,Gold,1.16f);
        int.TryParse(input,out int amount);
        int buyIn=Normalize(amount);
        bool valid=amount is >0 and <=MaxBuy && !fractional;
        if (custom)
        {
            Text(b,T("buy"),104,629,135,Paper);
            Button(b,"-",180,606,53,46,()=>{input=Normalize(buyIn-BuyStep).ToString();edit=fractional=false;});
            Button(b,edit?input+"|":Format(buyIn),241,606,175,46,()=>{edit=true;input="";fractional=false;},selected:edit);
            Button(b,"+",424,606,53,46,()=>{input=Normalize(buyIn+BuyStep).ToString();edit=fractional=false;});
            Text(b,valid?Format(buyIn/200)+" / "+Format(BigBlind(buyIn)):"-",580,629,179,Gold);
        }
        int gold=Game1.player.Money;
        Text(b,T("wallet")+"   "+Format(gold)+" G",custom?887:560,629,custom?388:780, gold<buyIn?new Color(255,144,109):Gold);
        Text(b,T("exchange"),212,688,355,Paper,.9f);
        Button(b,T("spectate"),408,660,248,55,()=>{buying=false;ClearInput();});
        if(!valid || gold<buyIn || v.OfferId==Guid.Empty || submittedOffer==v.OfferId)
        {
            Panel(b,667,660,414,55,Ink,Wood);
            Text(b,!valid?T("wholeBuy"):gold<buyIn?T("insufficient")+"   "+Format(buyIn)+" G":T("sync"),874,688,390,Paper);
        }
        else Button(b,T("purchase")+"   "+Format(buyIn)+" G",667,660,414,55,()=>
        {
            if(exited || !buying || submittedOffer==v.OfferId || mod.State?.OfferId!=v.OfferId) return;
            submittedOffer=v.OfferId;
            lastSubmit=elapsed;
            actions.Clear();
            ClearInput();
            mod.Send("join",buy:buyIn,offer:v.OfferId);
        },true);
    }

    private void Controls(SpriteBatch b,TableView v,int mine)
    {
        buying=edit=false;
        submittedOffer=Guid.Empty;
        if(mine<0)
        {
            Text(b,T("queued")+"   #"+v.Queue,560,586,980,Gold);
            Button(b,T("cancel"),394,623,332,66,()=>
            {
                cancelling=true;
                actions.Clear();
                mod.Send("leave");
            });
            return;
        }
        cancelling=false;
        if(mine!=v.Actor || v.Players[mine].Leaving)
        {
            string label = v.Farewell ? T("farewell") : v.Players[mine].Leaving ? T("leave") : v.Phase switch
            {
                Street.Waiting => T("awaiting"),
                Street.Result when Game1.timeOfDay>=2500 => T("closed"),
                Street.Result => T("next")+"   "+mod.Remaining(v)+"s",
                _ => T("watch")
            };
            Text(b,label,560,589,970,Gold,1.1f);
            for(int j=0;j<Math.Min(v.Plays.Length,3);j++)
            {
                var p=v.Plays[^(j+1)];
                int x=909-349*j;
                Panel(b,x-166,631,332,61,Pine,Wood);
                Text(b,Row(v,p),x,662,305,j==0?Gold:Paper,.94f);
            }
            return;
        }
        var op=v.Legal;
        if (op.CanRaise)
        {
            long low = Math.Min(op.Min,op.Max);
            target=Math.Clamp(target,low,op.Max);
            var labels=new[]{"1/4","1/2","100%","150%","200%",T("AllIn")};
            long[] amounts={op.Target(v.Current,v.Total,25),
                op.Target(v.Current,v.Total,50),op.Target(v.Current,v.Total,100),
                op.Target(v.Current,v.Total,150),op.Target(v.Current,v.Total,200),op.Max};
            for(int i=0;i<amounts.Length;i++)
            {
                long value=amounts[i];
                bool selected=!invalid && value==target && (target==op.Max ? i==amounts.Length-1 : Array.IndexOf(amounts,target)==i);
                Button(b,labels[i],32+i*116,558,112,49,()=>SetAmount(op,value),selected:selected);
            }
            Button(b,"-",32,625,55,58,()=>SetAmount(op,target-1));
            Fill(b,103,651,327,7,Wood);
            int slide=op.Max==low?327:(int)(327m*(target-low)/(op.Max-low));
            Fill(b,103,651,slide,7,Gold);
            Fill(b,96+slide,641,15,27,Gold);
            Fill(b,99+slide,644,9,9,Paper);
            Button(b,"+",446,625,55,58,()=>SetAmount(op,target+1));
            Button(b,amountEdit?draft+"|":Format(target),511,625,216,58,
                ()=>{amountEdit=true;invalid=true;fractional=false;draft="";focus=-1;},invalid,amountEdit);
            Text(b,T("betSize")+"   "+Format(low)+" - "+Format(op.Max),367,705,666,invalid?new Color(255,144,109):Paper,.8f);
        }
        else
        {
            Text(b,T("turnPrompt"),366,612,636,Gold,1.2f);
            Text(b,T("pot")+"   "+Format(v.Total),366,662,636,Paper);
        }
        Button(b,T("Fold")+"   F",746,558,147,62,()=>Submit(Move.Fold));
        Button(b,(op.Call==0?T("Check"):T("Call")+" "+Format(op.Call))+"   C",900,558,188,62,
            ()=>Submit(op.Call==0?Move.Check:Move.Call));
        if(op.CanRaise)
        {
            string label=T(target==op.Max?"confirmAll":v.Current==0?"Bet":"Raise");
            if(!invalid) Button(b,label+"   "+Format(target)+"    R",746,628,342,73,
                ()=>Submit(v.Current==0?Move.Bet:Move.Raise),true);
            else Text(b,T("betSize")+"   "+Format(Math.Min(op.Min,op.Max))+" - "+Format(op.Max),917,664,331,Gold);
        }
    }

    private void ClearInput()
    {
        focus=-1;
        edit=dragging=amountEdit=invalid=fractional=false;
    }

    private void ToggleHistory()
    {
        history=!history;
        selectedHand=0;
        page=0;
        ClearInput();
    }

    private void SetAmount(StardewHoldem.Core.Options op,long to)
    {
        amountEdit=invalid=fractional=false;
        target=Math.Clamp(to,Math.Min(op.Min,op.Max),op.Max);
    }

    private void Submit(Move move)
    {
        var v=mod.State;
        if (v==null || v.Actor<0 || v.Hand!=hand || seq!=v.Plays.Length || v.Actor!=v.Find(mod.LocalId)
            || v.Players[v.Actor].Leaving || Overlay || elapsed-lastSubmit<.4
            || submittedHand==v.Hand && submittedSeq==seq && elapsed-lastSubmit<1.5) return;
        bool raise=move is Move.Raise or Move.Bet;
        if (raise && (!v.Legal.CanRaise || invalid || target<Math.Min(v.Legal.Min,v.Legal.Max) || target>v.Legal.Max)) return;
        submittedHand=hand;
        submittedSeq=seq;
        lastSubmit=elapsed;
        ClearInput();
        mod.Send("act",move,raise?target:0);
    }

    private void Trigger(int i)
    {
        if(i>=0 && i<actions.Count) actions[i].Click();
    }
    public override void receiveLeftClick(int x,int y,bool playSound=true)
    {
        focus=-1;
        if(!Overlay && mod.State?.Legal.CanRaise==true && R(91,631,351,43).Contains(x,y))
        {
            dragging=true; leftClickHeld(x,y); return;
        }
        Trigger(actions.FindIndex(a=>a.Bounds.Contains(x,y)));
    }
    public override void leftClickHeld(int x,int y)
    {
        if(!dragging || Overlay || mod.State?.Legal is not {CanRaise:true} op) return;
        long min=Math.Min(op.Min,op.Max);
        decimal ratio=(decimal)Math.Clamp(((x-left)/zoom-103)/327f,0,1);
        SetAmount(op,min+(long)Math.Round((op.Max-min)*ratio,MidpointRounding.AwayFromZero));
    }
    public override void releaseLeftClick(int x,int y) => dragging=false;
    public override void receiveRightClick(int x,int y,bool playSound=true) => Back();
    public override void receiveScrollWheelAction(int direction)
    {
        if(inviting) ChangeInvitePage(-Math.Sign(direction));
        else if(history && !settings) page=Math.Max(0,page+Math.Sign(direction));
    }

    private void Back()
    {
        if (inviting) { inviting=false; actions.Clear(); }
        else if(settings) settings=false;
        else if(amountEdit) amountEdit=invalid=false;
        else if(history) {history=false;selectedHand=0;}
        else if(buying) buying=edit=false;
        else exitThisMenu();
        ClearInput();
    }

    private void Navigate(int delta)
    {
        if(actions.Count>0) focus=focus<0 ? 0 : (focus+delta+actions.Count)%actions.Count;
    }

    private void TypeAmount(Keys key,int? digit)
    {
        if (mod.State?.Legal is not {CanRaise:true} op) {ClearInput();return;}
        if (key==Keys.Enter) { if(!invalid) amountEdit=false; return; }
        if (key==Keys.Back && fractional) fractional=false;
        else if (key==Keys.Back && draft.Length>0) draft=draft[..^1];
        // Don't concatenate the digits in "42.5" into a 425-chip bet.
        if (key is Keys.Decimal or Keys.OemPeriod or Keys.OemComma) fractional=true;
        if (fractional) { invalid=true; return; }
        if (digit.HasValue && draft.Length<18) draft+=digit.Value.ToString();
        invalid=!long.TryParse(draft,out long chips) || chips<Math.Min(op.Min,op.Max) || chips>op.Max;
        if (!invalid) target=chips;
    }

    public override void receiveKeyPress(Keys key)
    {
        int? digit=key is >=Keys.D0 and <=Keys.D9 ? key-Keys.D0 : key is >=Keys.NumPad0 and <=Keys.NumPad9 ? key-Keys.NumPad0 : null;
        if(Game1.chatBox?.isActive()==true) return;
        if(key==Keys.Escape) Back();
        else if(!Overlay && amountEdit) TypeAmount(key,digit);
        else if(!Overlay && buying && Context.IsMainPlayer && mod.State?.CanConfigure==true &&
            (key is Keys.Decimal or Keys.OemPeriod or Keys.OemComma)) {fractional=true;edit=true;}
        else if(!Overlay && buying && key==Keys.Back && fractional) fractional=false;
        else if(!Overlay && buying && digit.HasValue && !fractional && Context.IsMainPlayer && mod.State?.CanConfigure==true)
        {
            if(!edit) input="";
            if(int.TryParse(input+digit.Value,out int value) && value<=MaxBuy) input=value.ToString();
            edit=true;
        }
        else if(!Overlay && buying && key==Keys.Back && input.Length>0 && Context.IsMainPlayer && mod.State?.CanConfigure==true) {input=input[..^1];edit=true;}
        else if(key is Keys.Tab or Keys.Right or Keys.Down) Navigate(1);
        else if(key is Keys.Left or Keys.Up) Navigate(-1);
        else if(key is Keys.Enter or Keys.Space) Trigger(focus);
        else if(!Overlay && !buying && !edit && mod.State is { } v)
        {
            var keyboard=Keyboard.GetState();
            if (keyboard.IsKeyDown(Keys.LeftAlt) || keyboard.IsKeyDown(Keys.RightAlt) ||
                keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl) ||
                keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift)) return;
            if(key==Keys.F) Submit(Move.Fold);
            if(key==Keys.C) Submit(v.Legal.Call>0?Move.Call:Move.Check);
            if(key==Keys.R) Submit(v.Current==0?Move.Bet:Move.Raise);
        }
    }
    public override void receiveGamePadButton(Buttons b)
    {
        if(b==Buttons.B) Back();
        else if(b==Buttons.A) Trigger(focus);
        else if(b is Buttons.DPadUp or Buttons.DPadLeft or Buttons.LeftThumbstickLeft or Buttons.LeftThumbstickUp) Navigate(-1);
        else if(b is Buttons.DPadDown or Buttons.DPadRight or Buttons.LeftThumbstickRight or Buttons.LeftThumbstickDown) Navigate(1);
    }
    protected override void cleanupBeforeExit()
    {
        if(!exited) {exited=true;mod.Send("leave");}
        base.cleanupBeforeExit();
    }
}
