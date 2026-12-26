using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewHoldem.Core;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using static StardewHoldem.Core.Chips;

namespace StardewHoldem;

internal sealed partial class TableMenu : IClickableMenu
{
    private readonly ModEntry mod;
    private readonly List<(Rectangle Bounds, Action Click)> actions = new();
    private float zoom;
    private int left, top, focus = -1, page;
    private int hand = -1, seq = -1, boardCount;
    private long target;
    private bool history, buying = true, edit, exited, dragging;
    private string input = "";
    private double animation, elapsed, lastSubmit = -1;
    private int previousBoard, submittedHand = -1, submittedSeq = -1;
    private bool wide, settings, amountEdit, fresh, animated, invalid;
    private bool Overlay => inviting || settings || history && !wide;
    private sealed record LogRow(string Label,Color Tint,int[]? Cards=null);
    private readonly List<(int Hand,List<LogRow> Rows)> recent = new();
    private List<LogRow> currentRows = new();
    private int selectedHand;
    private Street lastPhase = Street.Waiting;
    private string draft = "";
    private static readonly Color Brick = new(154,61,41), Teal = new(44,124,109);
    private static readonly Color Ink = new(50,24,32), Wood = new(123,58,42), Rim = new(203,120,57),
        Gold = new(255,204,103), Paper = new(255,243,202), Pine = new(16,58,51), Felt = new(30,104,77);

    // Opponents clockwise from the local player. The physical seat number never rotates.
    // Leave the band below the header clear for two lines of table talk and its pointer.
    private static readonly Point[][] Opponents =
    {
        Array.Empty<Point>(),
        new Point[] { new(50,15) },
        new Point[] { new(24,26),new(76,26) },
        new Point[] { new(12,50),new(50,15),new(88,50) },
        new Point[] { new(12,57),new(28,26),new(72,26),new(88,57) },
        new Point[] { new(12,55),new(24,26),new(50,14),new(76,26),new(88,55) }
    };

    private static Point Anchor(int index,int count,int mine)
    {
        int offset = (index - Math.Max(0,mine) + count) % count;
        if (offset == 0) return new(560,480);
        var p = Opponents[count-1][offset-1];
        return new(1120*p.X/100,80+458*p.Y/100);
    }

    private string T(string key) => mod.T(key);

    public TableMenu(ModEntry mod)
    {
        this.mod = mod;
        Resize();
    }

    private void Resize()
    {
        wide = Game1.uiViewport.Width >= 1024 && Game1.uiViewport.Height > 540;
        int designWidth = history && wide && !settings && !inviting ? 1460 : 1120;
        zoom = Math.Min(1.55f,Math.Min((Game1.uiViewport.Width-16f)/designWidth,(Game1.uiViewport.Height-16)/740f));
        left = (Game1.uiViewport.Width-(int)(designWidth*zoom))/2;
        top = (Game1.uiViewport.Height-(int)(740*zoom))/2;
        xPositionOnScreen = left; yPositionOnScreen = top;
        width = (int)(designWidth*zoom); height = (int)(740*zoom);
    }
    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds) => Resize();
    private Rectangle R(int x,int y,int w,int h) => new(left+(int)(x*zoom), top+(int)(y*zoom),
        Math.Max(1,(int)Math.Ceiling(w*zoom)),Math.Max(1,(int)Math.Ceiling(h*zoom)));

    private void Fill(SpriteBatch b,int x,int y,int w,int h,Color color) =>
        b.Draw(Game1.staminaRect,R(x,y,w,h),color);

    private void Panel(SpriteBatch b,int x,int y,int w,int h,Color body,Color edge)
    {
        Fill(b,x+5,y,w-10,h,Ink);
        Fill(b,x,y+5,w,h-10,Ink);
        Fill(b,x+4,y+4,w-8,h-8,edge);
        Fill(b,x+7,y+7,w-14,h-14,body);
    }

    private void Text(SpriteBatch b,string text,int x,int y,int limit,Color color,float size=1)
    {
        var font = Game1.smallFont;
        var bounds=font.MeasureString(text);
        float s = Math.Min(size,limit/Math.Max(1,bounds.X))*zoom;
        float center = bounds.Y*.5f;
        if (LocalizedContentManager.CurrentLanguageCode == LocalizedContentManager.LanguageCode.ko)
        {
            var ink = FontMetrics.Ink(font,text);
            center = ink.Center;
            s = Math.Min(s,23f*size*zoom/ink.Height);
        }
        var pos = new Vector2(left+x*zoom,top+y*zoom) - new Vector2(bounds.X*.5f,center)*s;
        b.DrawString(font,text,new Vector2((int)pos.X,(int)pos.Y),color,0,Vector2.Zero,s,SpriteEffects.None,1);
    }

    private void Button(SpriteBatch b,string label,int x,int y,int w,int h,Action click,bool special=false,bool selected=false)
    {
        var r = R(x,y,w,h);
        bool lit = focus==actions.Count || r.Contains(Game1.getMouseX(),Game1.getMouseY());
        actions.Add((r,click));
        Panel(b,x,y,w,h,lit?Gold:selected?Teal:special?Brick:Pine,lit?Paper:selected||special?Gold:Rim);
        Text(b,label,x+w/2,y+h/2,w-15,lit?Ink:Paper,h<48?.88f:1f);
    }

    private void Oval(SpriteBatch b,int rx,int ry,Color color)
    {
        for(int y=-ry;y<ry;y+=6)
        {
            int x=(int)(rx*Math.Sqrt(1-Math.Pow((y+3.0)/ry,2)));
            Fill(b,560-x,310+y,x*2,6,color);
        }
    }

    private Rectangle Suit(int index)
    {
        int size = mod.Suits.Height;
        return new Rectangle(index*size,0,size,size);
    }

    private static Color CardInk(int card, bool onDark = false) => (card/13) switch
    {
        1 or 2 => onDark ? new Color(255,137,118) : new Color(178,36,38),
        3 => onDark ? new Color(121,235,180) : new Color(0,100,68),
        _ => onDark ? Paper : Ink
    };

    private void Card(SpriteBatch b,int card,int x,int y,int w,bool win=false)
    {
        int h=w*4/3;
        Fill(b,x+2,y+3,w,h,Ink*.55f);
        if(win) Fill(b,x-4,y-4,w+8,h+8,Gold);
        Fill(b,x,y,w,h,new Color(255,245,212));
        if(card<0)
        {
            Fill(b,x+3,y+3,w-6,h-6,new Color(120,35,45));
            Fill(b,x+6,y+6,w-12,h-12,new Color(179,57,54));
            b.Draw(mod.Suits,R(x+w/4,y+h/2-w/4,w/2,w/2),Suit(0),Gold);
            return;
        }
        Color color = CardInk(card);
        string rank = Cards.Rank(card) switch {14=>"A",13=>"K",12=>"Q",11=>"J",int r=>r.ToString()};
        Text(b,rank,x+w/2,y+h/4,w-6,color,w/40f);
        int side=w/2;
        b.Draw(mod.Suits,R(x+(w-side)/2,y+h-side-w/8,side,side),Suit(card/13),color);
    }

    private void Chip(SpriteBatch b,int x,int y,Color color)
    {
        Fill(b,x+3,y-1,16,14,Ink);
        Fill(b,x,y+2,22,8,Ink);
        Fill(b,x+2,y+2,18,6,color);
        Fill(b,x+5,y,12,10,color);
        Fill(b,x+5,y+1,12,2,Paper);
        Fill(b,x+5,y+7,12,2,Paper);
        Fill(b,x+1,y+4,4,2,Paper);
        Fill(b,x+17,y+4,4,2,Paper);
    }

    private void Trim(SpriteBatch b,TableView v)
    {
        Fill(b,34,70,1052,2,Wood);
        Fill(b,34,71,1052,1,Rim);
        Fill(b,34,544,1052,2,Wood);
        Fill(b,34,545,1052,1,Rim);
        for(int i=0;i<32;i++)
        {
            double a=Math.PI*i/16;
            int x=557+(int)(483*Math.Cos(a)),y=307+(int)(203*Math.Sin(a));
            Fill(b,x,y,6,6,Gold);
            Fill(b,x,y,3,3,Paper);
        }
        // Small jacquard diamonds along the felt; never cover cards or betting labels.
        for(int i=-4;i<=4;i++)
        for(int j=-2;j<=2;j++)
        {
            if(Math.Abs(i)<3 || i*i+j*j*2>20) continue;
            int x=560+i*82, y=310+j*43;
            b.Draw(mod.Suits,R(x-7,y-7,15,15),Suit((i+4)%4),Pine*.35f);
        }
        if(v.Total<=0) return;
        int count=Math.Min(5,1+(int)(v.Total/v.Blind/5));
        for(int i=0;i<count;i++)
        {
            Chip(b,445,238-i*6,new Color(198,63,44));
            Chip(b,653,238-i*6,new Color(41,106,149));
        }
    }

    private void PositionChips(SpriteBatch b, TableView v, int i, Point anchor, bool hero)
    {
        if (v.Button<0 || (i!=v.Button && i!=v.Small && i!=v.Big)) return;
        // Keep the markers on the felt, outside portraits, cards and bets.
        int x=anchor.X, y=anchor.Y;
        bool dual = i==v.Button && i==v.Small;
        if (y==480) { x-=(hero?238:147)+(dual?21:0); y-=15; }
        else if (x==560 && dual) { x-=169; y+=21; }
        else if (x==560) { x-=146; y+=32; }
        else if (y<210) { x=Math.Clamp(x,296,824); y+=75; }
        else x+=x<560?143:-143;

        void Badge(int cx,string label,Color face,Color ink)
        {
            void Disc(int r, int dy,Color c)
            {
                Fill(b,cx-r,y+dy-r+8,2*r,2*r-16,c);
                Fill(b,cx-r+3,y+dy-r+4,2*r-6,2*r-8,c);
                Fill(b,cx-r+8,y+dy-r,2*r-16,2*r,c);
            }
            Disc(19,2,Ink);
            Disc(18,0,Ink);
            Disc(16,0,face);
            Fill(b,cx-3,y-16,6,3,ink);
            Fill(b,cx-3,y+13,6,3,ink);
            Fill(b,cx-16,y-3,3,6,ink);
            Fill(b,cx+13,y-3,3,6,ink);
            Text(b,label,cx,y,24,ink,label.Length==1?1.02f:.78f);
        }
        if (i==v.Button) Badge(x-(dual?20:0),"D",Paper,Ink);
        if (i==v.Small) Badge(x+(dual?20:0),"SB",new Color(39,99,163),Color.White);
        if (i==v.Big) Badge(x,"BB",new Color(172,48,40),Paper);
    }

    private void Pocket(SpriteBatch b,TableView v,int i,int x,int y,int size,bool win)
    {
        var p = v.Players[i];
        if (v.Phase == Street.Waiting) return;
        bool folded = p.Folded && animated && v.Plays[^1].Index == i && animation < .28;
        if (p.Folded && !folded) return;
        int n = v.Players.Length;
        for (int j=0;j<2;j++)
        {
            int card = p.Hole.Length == 2 ? p.Hole[j] : -1;
            int order = (i - v.Small + n) % n + n*j;
            double delay = order * Math.Min(.07,.48/(2*n-1));
            double progress = fresh ? Math.Clamp((animation-delay)/.3,0,1) : 1;
            if (progress <= 0) continue;
            double fly = folded ? animation/.28 : Math.Pow(1-progress,3);
            int w = (int)(size*(1-.38*fly));
            int dx = x + j*(size+6);
            Card(b,fly > 0 ? -1 : card,(int)(dx+(540-dx)*fly),(int)(y+(215-y)*fly),w,win && p.Best.Contains(card));
        }
    }

    private void Player(SpriteBatch b,TableView v,int i,Point anchor,int pot,bool hero)
    {
        var p = v.Players[i];
        bool active = i == v.Actor;
        bool winner = v.Pots.Length > 0 && v.Pots[pot].Winners.Contains(i);
        int w = hero ? 426 : 244, x = anchor.X - w/2, y = anchor.Y - 54;
        Panel(b,x,y,w,108,p.Folded ? Ink : active ? Brick : Pine,
            active || winner ? Gold : p.Folded ? Wood : new Color(84,154,118));
        string status = v.Phase==Street.Result ? (p.Net>0?"+":"")+Format(p.Net)
            : p.Leaving?T("leave"):p.Folded?T("Fold"):p.AllIn?T("AllIn"):p.Bet>0?T("paid")+" "+Format(p.Bet):"";
        Color tint = p.Net<0 ? new Color(255,155,118) : Paper;
        if (hero)
        {
            Pocket(b,v,i,x+146,y+11,64,winner);
            Text(b,"#"+(i+1),x+75,y+24,119,Gold,.82f);
            Text(b,T("you")+"   "+Format(p.Stack),x+75,y+53,118,Paper,.97f);
            Text(b,status,x+75,y+82,120,tint,.88f);
            string rank = p.Folded ? T("Fold") : v.Board.Length>=3 && p.Hole.Length==2 ?
                T("rank"+(Cards.Best(p.Hole.Concat(v.Board).ToArray())>>20)) : "";
            Text(b,rank,x+352,y+33,119,Gold,.92f);
            if (active) Text(b,T("turnPrompt")+" "+mod.Remaining(v)+"s",x+352,y+68,119,Paper,.87f);
            else if (winner) Text(b,"+"+Format(v.Pots[pot].Award(i)),x+352,y+68,119,Paper,.9f);
        }
        else
        {
            var portrait = p.Id.StartsWith("n:",StringComparison.Ordinal) ? Game1.getCharacterFromName(p.Name)?.Portrait : null;
            if (portrait!=null)
                b.Draw(portrait,R(x+12,y+13,55,55),new Rectangle(0,0,64,64),p.Folded?Color.Gray:Color.White);
            else b.Draw(mod.Suits,R(x+21,y+22,36,36),Suit(i%4),Gold);
            Text(b,"#"+(i+1),x+44,y+84,72,Gold,.74f);
            Text(b,mod.Display(p),x+113,y+25,88,Paper,.92f);
            Text(b,Format(p.Stack),x+113,y+54,91,Gold,.87f);
            Text(b,status,x+118,y+84,84,tint,.8f);
            Pocket(b,v,i,x+161,y+19,34,winner);
            if (active) Text(b,mod.Remaining(v)+"s",x+198,y+83,65,Gold,.78f);
            else if (!p.Folded && p.Best.Length==5)
                Text(b,T("rank"+(Cards.Best(p.Best)>>20)),x+197,y+83,70,Gold,.76f);
        }
        PositionChips(b,v,i,anchor,hero);
        if (active) Fill(b,x+8,y+99,(int)((w-16)*Math.Clamp(v.Seconds/(p.Id.StartsWith("n:")?2:30),0,1)),3,Gold);
    }

    private string Row(TableView v,Play p)
    {
        string label = p.Move == Move.AllIn ? T("AllIn")+" "+T(p.Called?"Call":p.Price>0?"Raise":"Bet") : T(p.Move.ToString());
        return mod.Display(v.Players[p.Index])+"   "+label+(p.Paid>0?"   "+Format(p.Called?p.Paid:p.To):"");
    }

    private void Flights(SpriteBatch b,TableView v,int mine)
    {
        if (!animated || fresh || v.Plays.Length<=2) return;
        var p = v.Plays[^1];
        var center = new Point(555,225);
        Point Place(int i) => Anchor(i,v.Players.Length,mine);
        void Fly(Point from,Point to,double t,long amount)
        {
            if (t<0 || t>=1) return;
            int x = (int)(from.X+(to.X-from.X)*t)-10;
            int y = (int)(from.Y+(to.Y-from.Y)*t-40*Math.Sin(Math.PI*t));
            Chip(b,x,y,Rim);
            if (amount>=v.Blind*4) Chip(b,x,y-6,Gold);
        }
        if (p.Paid>0) Fly(Place(p.Index),center,animation/.35,p.Paid);
        double delay = Math.Max(p.Paid>0?.36:0,v.Board.Length>previousBoard?.4+(v.Board.Length-1)*.105:0);
        foreach (int i in v.Pots.SelectMany(pot=>pot.Winners).Distinct())
        {
            Fly(center,Place(i),(animation-delay)/.45,v.Pots.Sum(pot=>pot.Award(i)));
            delay+=.046;
        }
    }

    public override void update(GameTime time)
    {
        base.update(time);
        elapsed += time.ElapsedGameTime.TotalSeconds;
        animation += time.ElapsedGameTime.TotalSeconds;
        var v = mod.State;
        if (v==null) return;
        if (hand!=v.Hand || seq!=v.Plays.Length || lastPhase!=v.Phase)
        {
            bool changed = hand!=v.Hand;
            if (lastPhase==Street.Result && v.Phase!=Street.Result)
            {
                recent.Insert(0,(hand,currentRows));
                if (recent.Count>8) recent.RemoveAt(8);
                if (selectedHand!=0 && !recent.Any(h=>h.Hand==selectedHand)) selectedHand=0;
            }
            currentRows=LogRows(v);
            lastPhase=v.Phase;
            animated = !mod.ReduceMotion && hand>=0 && (changed ? v.Hand==hand+1 && v.Plays.Length==2 : seq+1==v.Plays.Length);
            fresh = animated && changed;
            previousBoard = changed ? 0 : boardCount;
            animation = 0;
            hand=v.Hand; seq=v.Plays.Length; boardCount=v.Board.Length;
            target=Math.Min(v.Legal.Min,v.Legal.Max);
            if (!settings) focus=-1;
            dragging=amountEdit=invalid=false;
            if (changed && selectedHand==0) page=0;
            if (inviting && v.Actor >= 0 && v.Players[v.Actor].Id == mod.LocalId)
            {
                inviting = false;
                actions.Clear();
                ClearInput();
            }
        }
        if (inviting && elapsed >= refreshAt) RefreshInvites();
        if (mod.ReduceMotion) animated=fresh=false;
    }

    private void Speech(SpriteBatch b, TableView v, int mine)
    {
        if (mod.Speaker(v) is not { } speech) return;
        int seat = v.Find(speech.Id);
        if (seat>=0) speech.AtSeat(b,Anchor(seat,v.Players.Length,mine),left,top,zoom,v.Farewell);
    }

    private void Board(SpriteBatch b,TableView v,int pot)
    {
        Text(b,T("pot")+"   "+Format(v.Total),560,229,176,Gold,1.15f);
        for(int i=0;i<5;i++)
        {
            int x=376+i*76;
            Fill(b,x,254,65,86,Pine);
            if(i>=v.Board.Length) continue;
            bool best=v.Pots.Length>0 && v.Pots[pot].Winners.Any(j=>v.Players[j].Best.Contains(v.Board[i]));
            double delay = (i<3 || v.Phase==Street.Result ? i : 0)*.105;
            double t = animated && i>=previousBoard ? Math.Clamp((animation-delay)/.4,0,1) : 1;
            if (t<=0) continue;
            if (t<1)
            {
                int width=Math.Max(2,(int)(65*Math.Abs(2*t-1)));
                Fill(b,x+(65-width)/2,254,width,86,t<.5?Brick:Paper);
            }
            else Card(b,v.Board[i],x,254,65,best);
        }
        if(v.Pots.Length>0)
        {
            var result=v.Pots[pot];
            string names=string.Join(" / ",result.Winners.Select(i=>mod.Display(v.Players[i])));
            Text(b,Pool(pot)+"   "+Format(result.Value)+"    "+names,560,366,514,Paper);
            Text(b,Category(result),560,396,490,Gold,1.08f);
        }
        else if(v.Plays.Length>0)
        {
            Text(b,Row(v,v.Plays[^1]),560,367,500,Paper,.96f);
            if(v.Actor>=0)
            {
                string status=v.Players[v.Actor].Id==mod.LocalId
                    ? T("Call")+"  "+Format(v.Legal.Call)+"     "+T("odds")+"  "+(v.PotOdds()?.Required.ToString("P1")??"-")
                    : mod.Display(v.Players[v.Actor])+"   "+T("thinking");
                if (v.Players[v.Actor].Id==mod.LocalId && v.Legal.Call==0) status=T("noCall");
                Text(b,status,560,396,460,Gold,.9f);
            }
        }
        else Text(b,T("awaiting"),560,376,500,Paper);
    }
    public override void draw(SpriteBatch b)
    {
        Resize();
        actions.Clear();
        b.Draw(Game1.staminaRect,new Rectangle(0,0,Game1.uiViewport.Width,Game1.uiViewport.Height),Color.Black*.63f);
        Panel(b,0,0,1120,740,Wood,Rim);
        Fill(b,12,12,1096,716,new Color(34,30,36));
        var v=mod.State;
        if(v==null)
        {
            Text(b,T("sync"),560,370,960,Paper);
            Button(b,T("exit"),990,18,110,44,()=>exitThisMenu());
        }
        else
        {
            bool host = Context.IsMainPlayer;
            Text(b,"Stardew Hold'em",host?130:156,29,host?200:249,Gold,1.08f);
            string time = Game1.getTimeOfDayString(Game1.timeOfDay);
            int clockX = host ? 130 : 156;
            if (mod.FreezeTime)
            {
                clockX -= 11;
                int x = clockX + (int)Math.Min(95,Game1.smallFont.MeasureString(time).X*.425f) + 9;
                Fill(b,x,46,5,14,Gold);
                Fill(b,x+9,46,5,14,Gold);
            }
            Text(b,time,clockX,53,190,
                Game1.timeOfDay>=2400 ? new Color(255,144,109) : Paper,.85f);
            string phase=T(v.Phase.ToString());
            if (v.Farewell)
                phase=$"{(v.Find(mod.LocalId)<0 ? T("farewell") : phase)} {mod.SecondsLeft(v):0.0}s";
            else if (v.Phase==Street.Result && Game1.timeOfDay<2500 && (v.Find(mod.LocalId)<0 || v.Queue>0))
                phase+=" "+mod.Remaining(v)+"s";
            Text(b,$"#{v.Hand}    {phase}    {Format(v.Blind/2)} / {Format(v.Blind)}",host?378:474,40,host?255:358,Paper);
            if (!Overlay)
            {
                Button(b,history?T("back"):T("history"),669,18,171,44,ToggleHistory,selected:history);
                if (host)
                {
                    if (v.Actor >= 0 && v.Players[v.Actor].Id == mod.LocalId)
                        Text(b,T("inviteMenu"),588,40,128,Color.Gray,.88f);
                    else Button(b,T("inviteMenu"),516,18,146,44,OpenInvites);
                }
                Button(b,T("settings"),847,18,125,44,()=>{settings=true;ClearInput();});
                Button(b,T("exit"),979,18,114,44,()=>exitThisMenu());
            }
            Oval(b,509,222,Ink); Oval(b,501,216,Rim); Oval(b,491,210,Wood);
            Oval(b,476,198,Gold); Oval(b,470,192,Felt); Oval(b,448,174,Pine); Oval(b,445,168,Felt);
            Trim(b,v);
            int mine=v.Find(mod.LocalId);
            int pot=v.Pots.Length>1 ? (int)(animation*v.Pots.Length/6)%v.Pots.Length : 0;
            for(int i=0;i<v.Players.Length;i++)
                Player(b,v,i,Anchor(i,v.Players.Length,mine),pot,i==mine);
            Board(b,v,pot);
            Flights(b,v,mine);
            if(!Overlay)
            {
                if (v.Farewell || elapsed >= noticeUntil) Speech(b,v,mine);
                if(mine<0 && v.Queue==0) Lobby(b,v);
                else Controls(b,v,mine);
            }
            else Fill(b,12,12,1096,716,Color.Black*.65f);
            if(inviting) InvitePanel(b,v);
            else if(settings) Preferences(b);
            else if(history) History(b,v);
            if (!inviting && !v.Farewell && elapsed < noticeUntil)
            {
                Panel(b,272,79,576,51,Brick,Gold);
                Text(b,notice,560,104,550,Paper);
            }
        }
        if(focus>=actions.Count) focus=-1;
        drawMouse(b);
    }

    private string Pool(int i) => i==0 ? T("main") : T("side")+" "+i;
    private string Category(Pot p) => T(p.Category<0?"uncontested":"rank"+p.Category);

    private void Preferences(SpriteBatch b)
    {
        bool single = TableClock.CanFreeze;
        int panelTop = single ? 131 : 172;
        Panel(b,293,panelTop,534,740-2*panelTop,Pine,Gold);
        Text(b,T("settings"),560,panelTop+49,448,Gold,1.2f);
        int y = panelTop+94;
        void Toggle(TableOption option, string label, bool enabled)
        {
            Button(b,label+"   "+T(enabled?"on":"off"),335,y,450,65,()=>mod.ToggleOption(option),selected:enabled);
            y += 82;
        }
        Toggle(TableOption.Sound,T("sound"),mod.Sound);
        Toggle(TableOption.ReduceMotion,T("reduce"),mod.ReduceMotion);
        if (single) Toggle(TableOption.FreezeTime,T("freezeTime"),mod.FreezeTime);
        Button(b,T("back"),415,y+34,290,63,Back);
    }

    // Keep only formatted public events. Never archive a view or a folded hand.
    private List<LogRow> LogRows(TableView v)
    {
        var rows=new List<LogRow>();
        foreach(var street in new[]{Street.Preflop,Street.Flop,Street.Turn,Street.River})
        {
            int end=street switch { Street.Flop=>3,Street.Turn=>4,Street.River=>5,_=>0 };
            if(v.Plays.Length==0 || v.Board.Length<end) continue;
            rows.Add(new(T(street.ToString()),Gold,end==0?null:v.Board[(end==3?0:end-1)..end]));
            foreach(var p in v.Plays.Where(p=>p.Street==street))
                rows.Add(new(Row(v,p),p.Move==Move.Fold?new Color(184,191,178):Paper));
        }
        foreach(var p in v.Players.Where(p=>p.Best.Length==5 && !p.Folded && p.Hole.Length==2))
            rows.Add(new(mod.Display(p)+"   "+T("rank"+(Cards.Best(p.Best)>>20)),Paper,p.Hole.ToArray()));
        foreach(var p in v.Players.Where(p=>p.Refund>0))
            rows.Add(new(mod.Display(p)+"   "+T("refund")+"   "+Format(p.Refund),Paper));
        if(v.Pots.Length>0) rows.Add(new(T("payouts"),Gold));
        for(int i=0;i<v.Pots.Length;i++)
        {
            var p=v.Pots[i];
            rows.Add(new(Pool(i)+"   "+Format(p.Value)+"   "+Category(p),Gold));
            foreach(int seat in p.Winners)
                rows.Add(new(mod.Display(v.Players[seat])+"   +"+Format(p.Award(seat)),new Color(151,238,179)));
        }
        return rows;
    }

    private void History(SpriteBatch b,TableView v)
    {
        int x=wide?1124:226,w=wide?336:668,mid=x+w/2;
        Panel(b,x,0,w,740,new Color(29,41,42),Rim);
        int index=recent.FindIndex(h=>h.Hand==selectedHand);
        var rows=index<0?currentRows:recent[index].Rows;
        int number=index<0?v.Hand:selectedHand;
        Text(b,T("history")+"  #"+number,mid,42,w-124,Gold,1f);
        if(index+1<recent.Count)
            Button(b,"<",x+14,19,45,46,()=>{selectedHand=recent[index+1].Hand;page=0;});
        if(index>=0)
            Button(b,">",x+w-59,19,45,46,()=>{selectedHand=index==0?0:recent[index-1].Hand;page=0;});
        Panel(b,x+13,74,w-26,114,Pine,Teal);
        if(v.PotOdds() is { } odds)
        {
            Text(b,"#"+v.Hand+"   "+T("Call")+"  "+Format(v.Legal.Call),mid,99,w-58,Paper,.9f);
            Text(b,T("available")+"  "+Format(odds.Available),mid,130,w-58,Paper,.9f);
            Text(b,T("required")+"  "+odds.Required.ToString("P1"),mid,161,w-58,Gold,.98f);
        }
        else
        {
            Text(b,"#"+v.Hand+"   "+T("pot")+"   "+Format(v.Total),mid,111,w-64,Gold,1.06f);
            Text(b,T("noCall"),mid,151,w-64,Paper,.92f);
        }
        int pages=Math.Max(1,(rows.Count+11)/12);
        page=Math.Clamp(page,0,pages-1);
        int end=rows.Count-page*12;
        Text(b,T("actions")+"   #"+number,mid,214,w-32,Gold,.91f);
        for(int i=Math.Max(0,end-12),y=249;i<end;i++,y+=34)
        {
            if(i%2==0) Fill(b,x+14,y-16,w-28,32,Pine*.8f);
            var row=rows[i];
            if (row.Cards is {Length:>0} cards)
            {
                int col=mid+(wide?90:137);
                Text(b,row.Label,mid-(wide?55:82),y,w-(wide?161:265),row.Tint,.85f);
                for(int j=0;j<cards.Length;j++)
                {
                    int c=cards[j],cx=col+(j*2-cards.Length+1)*19;
                    Color hue=CardInk(c,onDark:true);
                    Text(b,"23456789TJQKA"[c%13].ToString(),cx-9,y,16,hue,.84f);
                    b.Draw(mod.Suits,R(cx,y-7,14,14),Suit(c/13),hue);
                }
            }
            else Text(b,row.Label,mid,y,w-42,row.Tint,.87f);
        }
        Button(b,"<",x+20,657,60,55,()=>page=Math.Min(pages-1,page+1));
        Button(b,$"{T("back")}  {pages-page}/{pages}",x+87,657,w-174,55,ToggleHistory);
        Button(b,">",x+w-80,657,60,55,()=>page=Math.Max(0,page-1));
    }
}
