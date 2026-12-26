using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewHoldem.Core;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewModdingAPI.Utilities;
using StardewValley;

namespace StardewHoldem;

public sealed class Settings
{
    public int BuyIn { get; set; } = 1000;
    public bool ReduceMotion { get; set; }
    public bool Sound { get; set; } = true;
    public bool FreezeTime { get; set; }
    public bool ReplaceTable { get; set; } = true;
}

internal enum TableOption { Sound, ReduceMotion, FreezeTime }

// Optional Generic Mod Config Menu integration.
public interface IConfigMenu
{
    void Register(IManifest mod, Action reset, Action save, bool titleScreenOnly = false);
    void AddBoolOption(IManifest mod, Func<bool> getValue, Action<bool> setValue, Func<string> name,
        Func<string>? tooltip = null, string? fieldId = null);
    void AddNumberOption(IManifest mod, Func<int> getValue, Action<int> setValue, Func<string> name,
        Func<string>? tooltip = null, int? min = null, int? max = null, int? interval = null,
        Func<int,string>? formatValue = null, string? fieldId = null);
}

internal sealed class Request
{
    public string Kind { get; set; } = "";
    public int Hand { get; set; }
    public int Sequence { get; set; }
    public Move Move { get; set; }
    public long Amount { get; set; }
    public int Buy { get; set; }
    public Guid OfferId { get; set; }
}

public sealed class ModEntry : Mod
{
    private const string RequestType = "Holdem.Command.v3", ViewType = "Holdem.View.v4";
    private Settings config = new();
    private PokerTable table = null!;
    private Saloon saloon = null!;
    private VillagerInvitationService invitations = null!;
    internal int Slots => table.InvitationSlots;
    internal List<VillagerInvitationService.Candidate> Candidates() =>
        Context.IsMainPlayer ? invitations.List(table) : new();
    internal void Invite(NPC n, bool cancel)
    {
        if (Context.IsMainPlayer) invitations.Toggle(table,n,cancel);
    }
    private void Notify(string name, string reason)
    {
        string text = name + " - " + T(reason);
        if (Game1.activeClickableMenu is TableMenu menu) menu.InviteNotice(text);
        else Game1.addHUDMessage(new HUDMessage(text, HUDMessage.error_type));
    }
    private readonly PerScreen<SpeechBubble?> speech = new(() => null);
    internal SpeechBubble? Speaker(TableView v)
    {
        if (Game1.eventUp || speech.Value is not { } s || s.Hand!=v.Hand ||
            v.Remark is not { } line || s.Number!=line.Number || s.Until<=clock.Value) return null;
        if (s.Language != LocalizedContentManager.CurrentLanguageCode)
            speech.Value = new SpeechBubble(s.Hand,s.Number,s.Id,RemarkText(v,line),s.Until);
        return speech.Value;
    }

    private string RemarkText(TableView view, TableRemark line)
    {
        var translation = Helper.Translation.Get(line.Key);
        if (view.Farewell && !translation.HasValue()) return T("bye.Busy.short1");
        return translation.HasValue() ? translation.ToString() :
            T("bubble."+(view.Plays.LastOrDefault(p=>view.Players[p.Index].Id==line.Speaker)?.Move ?? Move.Check));
    }
    private readonly PerScreen<TableView?> screen = new(() => null);
    private readonly PerScreen<double> elapsed = new(() => 0);
    private readonly PerScreen<double> clock = new(() => 0);
    private readonly PerScreen<double> received = new(() => 0);
    internal double SecondsLeft(TableView v) => Math.Max(0,v.Seconds-(clock.Value-received.Value));
    internal int Remaining(TableView v) => Math.Max(1,(int)Math.Ceiling(SecondsLeft(v)));
    private double accumulator;
    private int sent = -1;
    private string[] villagers = Array.Empty<string>();
    private bool initialized;
    internal Texture2D Suits { get; private set; } = null!;
    internal bool Sound => config.Sound;
    internal bool ReduceMotion => config.ReduceMotion;
    internal bool FreezeTime => TableClock.CanFreeze && config.FreezeTime;
    internal void ToggleOption(TableOption option)
    {
        switch (option)
        {
            case TableOption.Sound: config.Sound = !config.Sound; break;
            case TableOption.ReduceMotion: config.ReduceMotion = !config.ReduceMotion; break;
            case TableOption.FreezeTime when TableClock.CanFreeze: config.FreezeTime = !config.FreezeTime; break;
            default: return;
        }
        Helper.WriteConfig(config);
    }
    internal TableView? State => screen.Value;
    internal static string Key(long user) => "p:" + user;
    internal string LocalId => Key(Game1.player.UniqueMultiplayerID);
    internal string T(string name) => Helper.Translation.Get(name).ToString();
    internal string Display(PlayerView player) => player.Id == LocalId ? T("you") : player.Id.StartsWith("n:",StringComparison.Ordinal)
        ? Game1.getCharacterFromName(player.Name)?.displayName ?? player.Name : player.Name;

    public override void Entry(IModHelper helper)
    {
        TableClock.Install(ModManifest.UniqueID);
        config = helper.ReadConfig<Settings>();
        config.BuyIn = Chips.Normalize(config.BuyIn);
        saloon = new Saloon(helper, Monitor, () => config.ReplaceTable);
        invitations = new VillagerInvitationService(saloon,Monitor,Notify,T);
        table = new(config.BuyIn) { BackgroundDecisions = true, Guests = invitations };
        GameLocation.RegisterTileAction(Saloon.Action, Open);
        var e = helper.Events;
        e.GameLoop.GameLaunched += (_,_) => RegisterConfig();
        e.GameLoop.DayStarted += (_,_) => Reset(true);
        e.GameLoop.DayEnding += (_,_) => Reset(false);
        e.GameLoop.ReturnedToTitle += (_,_) => Reset(false);
        e.GameLoop.UpdateTicked += Update;
        e.Player.Warped += (_, args) =>
        {
            if (!args.IsLocalPlayer) return;
            if (args.OldLocation?.Name == "Saloon") { Send("leave"); screen.Value = null; speech.Value = null; }
            if (args.NewLocation.Name == "Saloon") Send("sync");
        };
        e.Multiplayer.ModMessageReceived += Receive;
        e.Multiplayer.PeerDisconnected += (_, args) =>
        {
            if (Context.IsMainPlayer) table.Disconnect(Key(args.Peer.PlayerID));
        };
        e.Display.RenderedWorld += (_, args) =>
        {
            if (Context.IsWorldReady && Game1.currentLocation.Name == "Saloon" && State != null && config.ReplaceTable)
            {
                Saloon.Draw(args.SpriteBatch, State, clock.Value);
                if (Game1.activeClickableMenu == null && !Game1.dialogueUp)
                    Speaker(State)?.InRoom(args.SpriteBatch);
            }
        };
    }

    private void Reset(bool active)
    {
        screen.Value = null;
        speech.Value = null;
        if (Context.ScreenId != 0 || (!Context.IsMainPlayer && active)) return;
        table.Close();
        invitations.Clear();
        saloon.Clear();
        initialized = active;
        table = new(config.BuyIn) { BackgroundDecisions = true, Guests = invitations };
        villagers = Array.Empty<string>();
        accumulator = 0;
        sent = -1;
    }

    private void RegisterConfig()
    {
        Suits = Helper.ModContent.Load<Texture2D>("assets/Suits.png");
        var menu = Helper.ModRegistry.GetApi<IConfigMenu>("spacechase0.GenericModConfigMenu");
        if (menu == null) return;
        menu.Register(ModManifest, () => config = new(), () =>
        {
            Helper.WriteConfig(config);
            table.Configure(config.BuyIn);
            Helper.GameContent.InvalidateCache("Maps/Saloon");
            Helper.GameContent.InvalidateCache("Characters/schedules/Sam");
        }, titleScreenOnly: true);
        menu.AddBoolOption(ModManifest, () => config.ReplaceTable, v => config.ReplaceTable = v, () => T("enable"));
        menu.AddBoolOption(ModManifest, () => config.Sound, v => config.Sound = v, () => T("sound"));
        menu.AddBoolOption(ModManifest, () => config.ReduceMotion, v => config.ReduceMotion = v, () => T("reduce"));
        menu.AddBoolOption(ModManifest, () => config.FreezeTime, v => config.FreezeTime = v,
            () => T("freezeTime"), () => T("freezeTimeHint"));
        menu.AddNumberOption(ModManifest, () => config.BuyIn, v => config.BuyIn = Chips.Normalize(v), () => T("buy"), min:Chips.BuyStep, max:Chips.MaxBuy, interval:Chips.BuyStep);
    }

    private bool Open(GameLocation location, string[] args, Farmer player, Point tile)
    {
        if (!config.ReplaceTable || !player.IsLocalPlayer || !Context.IsPlayerFree || !Saloon.HasTable(location)) return false;
        if (!Context.IsMainPlayer && !Compatible(Game1.MasterPlayer.UniqueMultiplayerID))
        {
            Game1.showRedMessage(T("missing"));
            return true;
        }
        Send("sync");
        Game1.activeClickableMenu = new TableMenu(this);
        return true;
    }

    private bool Compatible(long id)
    {
        var peer = Helper.Multiplayer.GetConnectedPlayer(id);
        return peer != null && (peer.IsSplitScreen || peer.GetMod(ModManifest.UniqueID)?.Version.Equals(ModManifest.Version) == true);
    }

    internal void Send(string kind, Move move = Move.None, long amount = 0, int buy = 0, Guid offer = default)
    {
        if (!Context.IsWorldReady) return;
        var command = new Request { Kind = kind, Hand = State?.Hand ?? 0, Sequence = State?.Plays.Length ?? 0,
                                    Move = move, Amount = amount, Buy = buy, OfferId = offer };
        if (Context.IsMainPlayer)
        {
            Handle(Game1.player,command);
            Accept(table.View(LocalId));
        }
        else if (Compatible(Game1.MasterPlayer.UniqueMultiplayerID))
            Helper.Multiplayer.SendMessage(command, RequestType, new[]{ModManifest.UniqueID}, new[]{Game1.MasterPlayer.UniqueMultiplayerID});
    }

    private void Receive(object? sender, ModMessageReceivedEventArgs e)
    {
        if (!Context.IsWorldReady || e.FromModID != ModManifest.UniqueID || !config.ReplaceTable) return;
        if (Context.IsMainPlayer && e.Type == RequestType && Compatible(e.FromPlayerID))
        {
            var who = Game1.GetPlayer(e.FromPlayerID, onlyOnline: true);
            if (who == null) return;
            Handle(who,e.ReadAs<Request>());
            Push(who);
        }
        else if (!Context.IsMainPlayer && e.Type == ViewType && e.FromPlayerID == Game1.MasterPlayer.UniqueMultiplayerID
                 && Game1.currentLocation.Name == "Saloon") Accept(e.ReadAs<TableView>());
    }

    private void Handle(Farmer who, Request command)
    {
        string id = Key(who.UniqueMultiplayerID);
        if (command.Kind == "leave") { table.Leave(id); return; }
        if (who.currentLocation?.Name != "Saloon" || !Saloon.HasTable(who.currentLocation)) return;
        if (command.Kind == "sync") { table.Reconnect(id); return; }
        if (command.Kind == "join" && table.IsPresent(id)) return;
        if (Game1.timeOfDay >= 2500 && command.Kind != "act") return;
        if (command.Kind == "join")
        {
            if (!initialized || who.currentLocation.currentEvent != null) return;
            bool host = who.UniqueMultiplayerID == Game1.MasterPlayer.UniqueMultiplayerID;
            if (table.Purchase(id, who.Name, command.Buy, command.OfferId, host, new FarmWallet(who))
                && host && config.BuyIn != table.NextBuy)
            {
                config.BuyIn = table.NextBuy;
                Helper.WriteConfig(config);
            }
        }
        if (command.Kind == "act")
            table.Play(id,command.Hand,command.Sequence,command.Move,command.Amount);
    }

    private void Push(Farmer who)
    {
        long id = who.UniqueMultiplayerID;
        if (id == Game1.player.UniqueMultiplayerID) Accept(table.View(Key(id)));
        else if (Compatible(id))
            Helper.Multiplayer.SendMessage(table.View(Key(id)), ViewType,new[]{ModManifest.UniqueID},new[]{id});
    }

    private void Accept(TableView next)
    {
        var old = State;
        if (old != null && old.Version > next.Version) return;
        received.Value = clock.Value;
        screen.Value = next;
        if (Game1.eventUp || next.Remark is not { } line || line.Seconds<=0 ||
            !line.Speaker.StartsWith("n:",StringComparison.Ordinal) || next.Find(line.Speaker)<0)
            speech.Value = null;
        else if (old?.Remark?.Number != line.Number || old.Hand != next.Hand)
        {
            speech.Value = new SpeechBubble(next.Hand,line.Number,line.Speaker,RemarkText(next,line),clock.Value+line.Seconds);
        }
        if (old == null || old.Version == next.Version || Game1.currentLocation?.Name != "Saloon") return;
        bool watching = Game1.activeClickableMenu is TableMenu;
        if (config.Sound && (watching || Vector2.Distance(Game1.player.Tile,new(39,20)) < 8))
        {
            if (old.Phase != next.Phase && next.Phase == Street.Result) Game1.playSound("reward");
            else if (next.Board.Length > old.Board.Length || old.Hand != next.Hand) Game1.playSound("shwip");
            else if (next.Plays.Length > old.Plays.Length) Game1.playSound("coin");
        }
    }

    private void Update(object? sender, UpdateTickedEventArgs e)
    {
        if (!Context.IsWorldReady || !config.ReplaceTable) return;
        double dt = Math.Clamp(Game1.currentGameTime.ElapsedGameTime.TotalSeconds, .001, .25);
        clock.Value += dt;
        if (Game1.eventUp) speech.Value = null;
        if (Context.IsMainPlayer) table.LateNight = Game1.timeOfDay>=2300;
        elapsed.Value += dt;
        bool second = elapsed.Value >= 1;
        if (second) elapsed.Value = 0;
        if (!Context.IsMainPlayer)
        {
            if (second && Game1.currentLocation.Name == "Saloon" &&
                (State == null || (Game1.activeClickableMenu is TableMenu && (int)clock.Value % 10 == 0)))
                Send("sync");
            return;
        }
        if (!initialized) return;
        TableClock.Tick(Game1.currentGameTime, config.FreezeTime);
        var room = Game1.getLocationFromName("Saloon");
        if (room == null || !Saloon.HasTable(room) || room.currentEvent != null) return;
        if (!Context.IsMultiplayer && (Game1.eventUp || (Game1.activeClickableMenu != null && Game1.activeClickableMenu is not TableMenu))) return;
        bool quiet = !room.farmers.Any() && !table.Locked && !table.HasWaiters;
        if (second || sent < 0)
        {
            foreach (var p in Game1.getOnlineFarmers())
            {
                if (Game1.MasterPlayer.modData.Any()) new FarmWallet(p).Credit(0);
                if (p.currentLocation != room && table.IsPresent(Key(p.UniqueMultiplayerID)) && !table.IsDisconnected(Key(p.UniqueMultiplayerID)))
                    table.Leave(Key(p.UniqueMultiplayerID));
            }
            invitations.RetryReturns();
            villagers = invitations.Current(room);
            saloon.Position(room, table.Seats);
        }
        accumulator += dt;
        if (table.InFarewell || accumulator >= (quiet ? 1 : .08))
        {
            int recoveries = table.Recoveries;
            bool wasFarewell = table.InFarewell;
            if (wasFarewell && !second) villagers = invitations.Current(room);
            table.Tick(accumulator,villagers,Game1.timeOfDay < 2500,quiet);
            if (invitations.RoomChanged) villagers = invitations.Current(room);
            if (wasFarewell && !table.InFarewell) saloon.Position(room,table.Seats);
            if (table.Recoveries != recoveries)
                Monitor.Log($"NPC used fallback in hand #{table.HandNumber} after an unavailable or invalid decision.",LogLevel.Warn);
            accumulator = 0;
        }
        if (second || sent != table.Revision)
        {
            sent = table.Revision;
            foreach (var farmer in room.farmers) Push(farmer);
        }
    }
}
