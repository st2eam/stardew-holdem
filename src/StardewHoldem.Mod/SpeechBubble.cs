using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace StardewHoldem;

// One local bubble per screen. World drawing doesn't set a shared NPC dialogue field.
internal sealed class SpeechBubble
{
    internal readonly string Id, Text;
    internal readonly int Hand, Number;
    internal readonly double Until;
    internal readonly LocalizedContentManager.LanguageCode Language = LocalizedContentManager.CurrentLanguageCode;
    private static readonly Color Ink = new(50,24,32), Paper = new(255,243,202);
    private string[] rows = Array.Empty<string>();
    private int lastLimit, width;
    private float scale;
    private SpriteFont? font;

    public SpeechBubble(int hand, int number, string id, string text, double until)
        => (Hand,Number,Id,Text,Until) = (hand,number,id,text,until);

    private readonly float[] centers = new float[2];
    private int HalfHeight => rows.Length==1 ? 18 : 28;

    private void Measure(int limit)
    {
        if (font == Game1.smallFont && lastLimit == limit) return;
        lastLimit = limit;
        font = Game1.smallFont;
        float Span(string s) => font.MeasureString(s).X;
        float available = limit-20;
        scale = Math.Min(.94f,24f/FontMetrics.Ink(font,Text).Height);
        rows = SpeechLines.Wrap(Text,available/scale,Span);
        float length = 1;
        for (int i=0;i<rows.Length;i++)
        {
            var ink = FontMetrics.Ink(font,rows[i]);
            centers[i] = ink.Center;
            length = Math.Max(length,Span(rows[i]));
            if (rows.Length==2) scale = Math.Min(scale,20f/ink.Height);
        }
        scale = Math.Min(scale,available/length);
        width = Math.Clamp((int)Math.Ceiling(length*scale)+20,76,limit);
    }

    internal void AtSeat(SpriteBatch batch, Point seat, int left, int top, float zoom, bool farewell = false)
    {
        bool side = seat.X==560, upper = seat.Y<210;
        Measure(side ? 348 : 272);
        int x = side ? seat.X+134+width/2 : Math.Clamp(seat.X,width/2+17,1103-width/2);
        // Short goodbyes fit above the outer seats, clear of the adjacent
        // portraits which start at x=146. Longer lines keep the normal position.
        if (farewell && !side && !upper && width<=120)
        {
            upper = true;
            x = seat.X<560 ? 140-width/2 : 980+width/2;
        }
        // Seat panels extend 54 units from their anchor. Allow six for the tail and three clear.
        int y = side ? (upper ? 108 : seat.Y) : seat.Y+(upper ? -1 : 1)*(54+9+HalfHeight);
        int tip = side ? 0 : Math.Clamp(seat.X-x,10-width/2,width/2-10);
        Draw(batch,left+x*zoom,top+y*zoom,zoom,side,upper,tip);
    }

    internal void InRoom(SpriteBatch batch)
    {
        var villager = Game1.currentLocation.characters.FirstOrDefault(n=>n.Name==Id[2..]);
        if (villager == null || Game1.viewport.Width<120 || Game1.viewport.Height<80) return;
        var p = Game1.GlobalToLocal(Game1.viewport,villager.Position+new Vector2(32,-108));
        if (p.X<0 || p.X>Game1.viewport.Width || p.Y>Game1.viewport.Height) return;
        // The lower seats line up with the community cards. At the ends, leave the
        // upper villagers' faces clear too. Keep the tail attached to the speaker.
        var tile = villager.TilePoint;
        int left = 6, right = Game1.viewport.Width-6;
        int margin = tile.Y switch
        {
            22 when tile.X is 37 or 41 => 118,
            21 when tile.X is 36 or 42 => 164,
            _ => 0
        };
        if (margin>0)
        {
            int center = (int)Saloon.TableCenter.X;
            if (tile.X<39) right = Math.Min(right,center-margin);
            else left = Math.Max(left,center+margin);
        }
        // When Sam or another guest is at the end, moving sideways alone would
        // cover their head. Point up from below the lower seat in that case.
        bool occupied = margin==118 && Game1.currentLocation.characters.Any(n=>
            n.TilePoint.Y==21 && n.TilePoint.X==(tile.X<39 ? 36 : 42));
        bool above = margin==0 || (right-left>=160 && !occupied);
        if (!above) { left=6; right=Game1.viewport.Width-6; }
        Measure(Math.Min(336,right-left));
        float x = Math.Clamp(p.X,left+width/2,right-(width+1)/2);
        float y = above ? p.Y : p.Y+108+64+HalfHeight+9;
        int tip = Math.Clamp((int)MathF.Round(p.X-x),10-width/2,width/2-10);
        Draw(batch,x,Math.Clamp(y,HalfHeight+8,Game1.viewport.Height-HalfHeight-8),1,false,above,tip);
    }

    private void Draw(SpriteBatch b,float x,float y,float z,bool side,bool above,int tip=0)
    {
        void Fill(int dx,int dy,int w,int h,Color color)
        {
            int px(int offset) => (int)Math.Round(x+offset*z);
            int py(int offset) => (int)Math.Round(y+offset*z);
            b.Draw(Game1.staminaRect,new Rectangle(px(dx),py(dy),px(dx+w)-px(dx),py(dy+h)-py(dy)),color);
        }
        int edge = -width/2, half = HalfHeight;
        Fill(edge+4,-half,width-8,2*half,Ink);
        Fill(edge,4-half,width,2*half-8,Ink);
        Fill(edge+6,3-half,width-12,2*half-6,Paper);
        Fill(edge+3,6-half,width-6,2*half-12,Paper);
        for(int i=0;i<3;i++)
        {
            int n=10-3*i;
            if (side) Fill(edge-3*i,-n/2,4,n,Paper);
            else Fill(tip-n/2,above?half-4+3*i:-half-3*i,n,4,Paper);
        }
        for(int i=0;i<rows.Length;i++)
        {
            var w=font!.MeasureString(rows[i]).X*scale;
            var pos=new Vector2(x-w*z/2,y+((i-(rows.Length-1)*.5f)*24-centers[i]*scale)*z);
            b.DrawString(font,rows[i],new Vector2(MathF.Round(pos.X),MathF.Round(pos.Y)),Ink,0,Vector2.Zero,scale*z,SpriteEffects.None,1);
        }
    }
}
