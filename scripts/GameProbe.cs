using System.Reflection;
using System.Collections;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using xTile;

namespace Verify;
public sealed class CheckMod : Mod
{
    private int ticks;
    private string Folder => Path.GetFullPath(Path.Combine(Helper.DirectoryPath,"../.."));
    private void Log(string message) => File.AppendAllText(Path.Combine(Folder,"probe.txt"),message+Environment.NewLine);

    public override void Entry(IModHelper helper)
    {
        if (!File.Exists(Path.Combine(Folder,"isolated-test.flag"))) return;
        Log("Probe loaded");
        helper.Events.GameLoop.UpdateTicked += (_, e) =>
        {
            if(++ticks!=120 || Context.IsWorldReady) return;
            try
            {
                Probe("Vanilla");
                bool useSVE=File.Exists(Path.Combine(Constants.GamePath,"Mods","[CP] Stardew Valley Expanded","assets","Maps","Locations","Saloon.tbin"));
                helper.Events.Content.AssetRequested += (_,ar) =>
                {
                    if (useSVE && ar.NameWithoutLocale.IsEquivalentTo("Maps/Saloon"))
                        ar.LoadFrom(() =>
                        {
                            using var stream = File.OpenRead(Path.Combine(Constants.GamePath,"Mods","[CP] Stardew Valley Expanded","assets","Maps","Locations","Saloon.tbin"));
                            return xTile.Format.FormatManager.Instance.BinaryFormat.Load(stream);
                        },StardewModdingAPI.Events.AssetLoadPriority.Exclusive);
                };
                helper.GameContent.InvalidateCache("Maps/Saloon");
                if(useSVE) Probe("SVE");
                var schedule=helper.GameContent.Load<Dictionary<string,string>>("Characters/schedules/Sam");
                Log("Sam Fri pool action: "+schedule["Fri"].Contains("sam_pool"));
                useSVE=false;
                helper.GameContent.InvalidateCache("Maps/Saloon");
                Game1.game1.loadForNewGame(false);
                var room = Game1.getLocationFromName("Saloon");
                Log("Actual room action: "+room.doesTileHaveProperty(39,20,"Action","Buildings"));
                Log("Actual village: "+(Game1.getCharacterFromName("Sam")?.displayName??"missing"));
                Game1.currentLocation=room;
                Game1.player.currentLocation=room;
                Game1.player.Position=new Vector2(36,20)*64;
                Preview();
                Log("Done");
            }
            catch(Exception ex) { Log(ex.ToString()); }
            finally { Game1.game1.Exit(); }
        };
    }
    private void Probe(string kind)
    {
        var m=Helper.GameContent.Load<Map>("Maps/Saloon");
        Log(kind+" layers "+m.Layers.Count);
        int count=0;
        for(int y=19;y<=21;y++)
        for(int x=37;x<=41;x++)
        {
            var t=m.GetLayer(y==19?"Front":"Buildings").Tiles[x,y];
            if(t.TileIndex==(y-19)*5+x-37 && (y==19 || t.Properties["Action"]=="st2eam.StardewHoldem_Play")) count++;
        }
        if (count != 15 || m.GetLayer("Buildings").Tiles[33,17].Properties["Action"]!="Arcade_Prairie")
            throw new InvalidDataException("Table overlay "+kind);
        Log(kind+" matched "+count+" tiles, arcade="+m.GetLayer("Buildings").Tiles[33,17].Properties["Action"]+" sheet="+m.GetLayer("Front").Tiles[37,19].TileSheet.ImageSource);
    }

    private void Preview()
    {
        var reg=(IDictionary)typeof(GameLocation).GetField("registeredTileActions",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)!.GetValue(null)!;
        object mod=((Delegate)reg["st2eam.StardewHoldem_Play"]!).Target!;
        Type type=mod.GetType();
        var table=type.GetField("table",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(mod)!;
        Type tt=table.GetType();
        table=Activator.CreateInstance(tt,new object[]{1000, (int?)953})!;
        var id=type.GetProperty("LocalId",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(mod)!;
        
        string[] names={"Sam","Sebastian","Shane","Abigail","Maru"};
        tt.GetMethod("Tick")!.Invoke(table,new object[]{1.0,names,true,false});
        var next=tt.GetMethod("Tick")!;
        var read=tt.GetMethod("View")!;
        object With(object o,string property)=>o.GetType().GetProperty(property)!.GetValue(o)!;
        tt.GetMethod("Join",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(table,new object[]{id,"Guest"});
        for(int i=0;i<90;i++){
            var state=read.Invoke(table,new[]{id})!;
            int actor=(int)With(state,"Actor");
            var players=(Array)With(state,"Players");
            if(actor>=0 && (string)With(players.GetValue(actor)!,"Id")==id.ToString())break;
            next.Invoke(table,new object[]{3d,names,true,false});
        }
        var view=tt.GetMethod("View")!.Invoke(table,new object[]{id})!;
        type.GetMethod("Accept",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(mod,new[]{view});
        var menu=(IClickableMenu)Activator.CreateInstance(type.Assembly.GetType("StardewHoldem.TableMenu")!,new[]{mod})!;
        const BindingFlags hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        object Field(string name)=>menu.GetType().GetField(name,hidden)!.GetValue(menu)!;
        void Click(int x,int y)
        {
            var r=(Rectangle)menu.GetType().GetMethod("R",hidden)!.Invoke(menu,new object[]{x,y,2,2})!;
            menu.receiveLeftClick(r.X,r.Y);
            menu.releaseLeftClick(r.X,r.Y);
        }
        Capture(menu,"preview.png");
        var options=With(view,"Legal");
        if (!(bool)With(options,"CanRaise")) throw new Exception("Probe requires a live raise opportunity");
        Click(683,581);
        if ((long)Field("target")!=(long)With(options,"Max") || (int)Field("submittedHand")!=-1)
            throw new Exception("All-in must only select the amount");
        Capture(menu,"allin.png");
        Click(602,651);
        menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.R);
        if ((int)Field("submittedHand")!=-1) throw new Exception("Typing submitted a bet");
        menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.D4);
        menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.D2);
        menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Decimal);
        menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.D5);
        if (!(bool)Field("invalid") || (string)Field("draft")!="42") throw new Exception("Decimal guard");
        menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Back);
        menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Enter);
        if ((bool)Field("amountEdit") || (long)Field("target")!=42L) throw new Exception("Whole chip input");
        Click(469,648);
        if ((long)Field("target")!=43L) throw new Exception("One chip increment");
        Click(222,656);
        if ((long)Field("target")<=43L) throw new Exception("Slider");
        Click(601,650);
        menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Escape);
        Click(88,581);
        var quarter=options.GetType().GetMethod("Target")!.Invoke(options,new[]{With(view,"Current"),With(view,"Total"),25});
        if (!quarter!.Equals(Field("target"))) throw new Exception("1/4 preset");
        Click(436,581);
        var expected=options.GetType().GetMethod("Target")!.Invoke(options,new[]{With(view,"Current"),With(view,"Total"),150});
        if (!expected!.Equals(Field("target"))) throw new Exception("150% preset");
        Click(568,581);
        expected=options.GetType().GetMethod("Target")!.Invoke(options,new[]{With(view,"Current"),With(view,"Total"),200});
        if (!expected!.Equals(Field("target"))) throw new Exception("200% preset");
        Click(683,581);
        menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.R);
        if ((int)Field("submittedHand")!=(int)With(view,"Hand")) throw new Exception("Missing confirmation");
        Log("PASS select, decimal guard, 1/4, 150%, 200%, confirm");
        // Drive both keyboard and controller navigation without changing a save.
        menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Tab);
        menu.receiveGamePadButton(Microsoft.Xna.Framework.Input.Buttons.DPadRight);
        menu.receiveGamePadButton(Microsoft.Xna.Framework.Input.Buttons.DPadLeft);
        menu.receiveGamePadButton(Microsoft.Xna.Framework.Input.Buttons.A);
        if (!(bool)Field("history")) throw new Exception("Gamepad journal");
        Capture(menu,"history.png");

        var originalViewport=Game1.uiViewport;
        try
        {
            Game1.uiViewport=new xTile.Dimensions.Rectangle(0,0,960,540);
            Capture(menu,"compact-history.png");
            menu.receiveGamePadButton(Microsoft.Xna.Framework.Input.Buttons.B);
            Capture(menu,"compact.png");
            Click(735,40);
            Capture(menu,"compact-history.png");
            if (!(bool)menu.GetType().GetProperty("Overlay",hidden)!.GetValue(menu)!) throw new Exception("Compact overlay");
        }
        finally {Game1.uiViewport=originalViewport;}
        menu.receiveGamePadButton(Microsoft.Xna.Framework.Input.Buttons.B);
        var room=Game1.currentLocation;
        var boundary = type.GetField("saloon",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(mod)!;
        Game1.activeClickableMenu=null;
        var npcs=names.Select(name=>Game1.getCharacterFromName(name)!).ToList();
        for(int i=0;i<npcs.Count;i++) Game1.warpCharacter(npcs[i],room,new Vector2(35+i,18));
        var namesEligible=(string[])boundary.GetType().GetMethod("Villagers",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(boundary,new[]{room})!;
        Log("Eligible: "+string.Join(", ",namesEligible));
        boundary.GetType().GetMethod("Position")!.Invoke(boundary,new[]{room,With(table,"Seats")});
        Log("NPCs routed: "+string.Join("; ",npcs.Select(n=>n.Name+" "+n.temporaryController?.endPoint.ToString())));
        var goals=npcs.Where(n=>n.temporaryController!=null).ToDictionary(n=>n, n=>n.temporaryController.endPoint);
        for(int t=0;t<350;t++)
        foreach(var n in npcs)
            if(n.temporaryController!=null) n.update(new GameTime(TimeSpan.FromMilliseconds(t*16),TimeSpan.FromMilliseconds(16)),room);
        Log("NPCs arrived: "+string.Join("; ",npcs.Select(n=>n.Name+" "+n.TilePoint)));
        Log("Arrived at goal: "+goals.Count(kv=>kv.Key.TilePoint==kv.Value)+"/"+goals.Count);
        var action=tt.GetMethod("Play")!;
        var move=action.GetParameters()[3].ParameterType;
        for(int k=0;k<160;k++){
            object s=read.Invoke(table,new[]{id})!;
            var phase=With(s,"Phase").ToString();
            int turn=(int)With(s,"Actor");
            if(phase=="Result" && ((Array)With(s,"Board")).Length==5){
                type.GetMethod("Accept",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(mod,new[]{s});
                // The preview uses a seeded table. Make the host-only invitation
                // controls read the very same table as the preview's public view.
                var owner = type.GetField("table",hidden)!;
                object originalTable = owner.GetValue(mod)!;
                owner.SetValue(mod,table);
                if ((int)type.GetProperty("Slots",hidden)!.GetValue(mod)! != 0)
                    throw new Exception("Full preview must have zero invite slots");
                Capture(menu,"showdown.png");
                Click(588,40);
                if (!(bool)Field("inviting")) throw new Exception("Host invitation panel");
                Capture(menu,"invitations.png");
                var beforePage=(int)Field("invitePage");
                menu.receiveScrollWheelAction(-1);
                if (((IList)Field("candidates")).Count > 8 && (int)Field("invitePage") != beforePage+1)
                    throw new Exception("Invitation page");
                try
                {
                    Game1.uiViewport=new xTile.Dimensions.Rectangle(0,0,960,540);
                    Capture(menu,"compact-invitations.png");
                }
                finally { Game1.uiViewport=originalViewport; }
                menu.receiveGamePadButton(Microsoft.Xna.Framework.Input.Buttons.B);
                if ((bool)Field("inviting")) throw new Exception("Close invitation panel");
                owner.SetValue(mod,originalTable);
                Log("PASS full table blocks invitations, compact paging and controller back");
                Capture(menu,"showdown.png");
                Click(750,39);
                Capture(menu,"payouts.png");
                next.Invoke(table,new object[]{8.5d,names,true,false});
                var later=read.Invoke(table,new[]{id})!;
                type.GetMethod("Accept",hidden)!.Invoke(mod,new[]{later});
                Capture(menu,"deal.png");
                if (!(bool)Field("fresh")) throw new Exception("Missing deal");
                Click(1155,40);
                Capture(menu,"review.png");
                if ((int)Field("selectedHand")!=(int)With(s,"Hand")) throw new Exception("Missing previous hand");
                menu.receiveGamePadButton(Microsoft.Xna.Framework.Input.Buttons.B);
                Capture(menu,"next.png");
                Click(925,42);
                Capture(menu,"settings.png");
                if (!(bool)Field("settings")) throw new Exception("Settings");
                bool Frozen() => (bool)type.GetProperty("FreezeTime",hidden)!.GetValue(mod)!;
                if (Frozen()) throw new Exception("Game time should run by default");
                Click(560,420);
                if (!Frozen()) throw new Exception("Freeze time click");
                Capture(menu,"frozen-settings.png");
                for (int i=0;i<3;i++) menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Tab);
                menu.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Enter);
                if (Frozen()) throw new Exception("Resume time with keyboard");
                menu.receiveGamePadButton(Microsoft.Xna.Framework.Input.Buttons.A);
                if (!Frozen()) throw new Exception("Freeze time with controller");
                menu.receiveGamePadButton(Microsoft.Xna.Framework.Input.Buttons.B);
                Capture(menu,"frozen.png");
                if ((bool)Field("settings") || !Frozen()) throw new Exception("Frozen after settings close");
                Log("PASS freeze time by mouse, keyboard and controller");
                // End the hand, then close the table while all five NPCs are seated.
                for (int j=0;j<6;j++)
                {
                    var hand=read.Invoke(table,new[]{id})!;
                    var actor=(int)With(hand,"Actor");
                    if (actor<0) break;
                    var whoId=With(((Array)With(hand,"Players")).GetValue(actor)!,"Id");
                    action.Invoke(table,new[]{whoId,With(hand,"Hand"),((Array)With(hand,"Plays")).Length,Enum.Parse(move,"Fold"),0L});
                }
                next.Invoke(table,new object[]{6d,names,false,false});
                var speakers=new HashSet<string>();
                for (int j=0;j<5;j++)
                {
                    var bye=read.Invoke(table,new[]{id})!;
                    var line=With(bye,"Remark");
                    if (!(bool)With(bye,"Farewell") || !speakers.Add((string)With(line,"Speaker")) ||
                        With(bye,"Phase").ToString()!="Result" ||
                        Math.Abs((double)With(line,"Seconds")-.5)>1e-6) throw new Exception("Farewell sequence");
                    type.GetMethod("Accept",hidden)!.Invoke(mod,new[]{bye});
                    if(j==0) Capture(menu,"farewell.png");
                    if(j==1) Game1.uiViewport=new xTile.Dimensions.Rectangle(0,0,960,540);
                    if(j>0) Capture(menu,$"compact-farewell-{j}.png");
                    next.Invoke(table,new object[]{.5d,names,false,false});
                }
                Game1.uiViewport=originalViewport;
                if (((Array)With(read.Invoke(table,new[]{id})!,"Players")).Length!=0)
                    throw new Exception("Closing left occupied seats");
                Log("PASS 5 sequential farewell bubbles and closing");
                Log("PASS amount input, slider, deal, review and settings");
                Log("Showdown after "+k+" actions");
                break;
            }
            if(turn<0) { next.Invoke(table,new object[]{8d,names,true,false}); continue; }
            var people=(Array)With(s,"Players");
            var who=With(people.GetValue(turn)!,"Id");
            object legal=With(read.Invoke(table,new[]{who})!,"Legal");
            string decision=(long)With(legal,"Call")>0?"Call":"Check";
            action.Invoke(table,new object[]{who,With(s,"Hand"),((Array)With(s,"Plays")).Length,Enum.Parse(move,decision),0L});
        }
        boundary.GetType().GetMethod("Position")!.Invoke(boundary,new[]{room,Activator.CreateInstance(With(table,"Seats").GetType())});
        for(int t=0;t<300;t++)
        foreach(var n in npcs)
            if(n.temporaryController!=null) n.update(new GameTime(TimeSpan.FromMilliseconds(t*16),TimeSpan.FromMilliseconds(16)),room);
        Log("Returned: "+string.Join("; ",npcs.Select(n=>n.Name+" "+n.TilePoint)));
    }

    private void Capture(IClickableMenu menu,string filename)
    {
        var gd=Game1.graphics.GraphicsDevice;
        int w=Game1.uiViewport.Width,h=Game1.uiViewport.Height;
        Log($"Viewport {w} x {h}");
        using var target=new RenderTarget2D(gd,w,h,false,SurfaceFormat.Color,DepthFormat.None,0,RenderTargetUsage.PreserveContents);
        using var sprite=new SpriteBatch(gd);
        var original=gd.GetRenderTargets();
        gd.SetRenderTarget(target);
        gd.Clear(Color.Black);
        sprite.Begin(samplerState:SamplerState.PointClamp);
        menu.update(new GameTime());menu.update(new GameTime(TimeSpan.FromSeconds(.45),TimeSpan.FromSeconds(.45)));menu.draw(sprite);
        sprite.End();
        gd.SetRenderTargets(original);
        var pixels=new Color[w*h];
        target.GetData(pixels);
        int visible=pixels.Count(c=>c.R>45 || c.G>45 || c.B>45);
        Log(filename+" colored pixels "+visible+" draws "+gd.Metrics.DrawCount);
        if (visible < w*h/10) throw new Exception("Blank menu: "+filename);
        using var fs=File.Create(Path.Combine(Folder,filename));
        target.SaveAsPng(fs,w,h);
    }
}
