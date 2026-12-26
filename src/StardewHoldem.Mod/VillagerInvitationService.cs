using Microsoft.Xna.Framework;
using StardewHoldem.Core;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Pathfinding;

namespace StardewHoldem;

// Owned by the host, including for split screen. No farmhand request accepts an NPC ID.
internal sealed class VillagerInvitationService : ITableGuests
{
    private readonly Saloon saloon;
    private readonly IMonitor log;
    private readonly Action<string,string> notify;
    private readonly Func<string,string> translate;
    private sealed record Visit(NPC Npc, GameLocation From, Vector2 Position, int Facing,
        int Start, bool IgnoreSchedule, string? ScheduleKey);
    private readonly Dictionary<string, Visit> visits = new(StringComparer.Ordinal);
    private readonly HashSet<string> returning = new(StringComparer.Ordinal);
    internal bool RoomChanged { get; private set; }

    internal VillagerInvitationService(Saloon saloon, IMonitor log, Action<string,string> notify, Func<string,string> translate)
    {
        this.saloon = saloon;
        this.log = log;
        this.notify = notify;
        this.translate = translate;
    }

    internal sealed record Candidate(NPC Person, string Place, string State);
    private static bool Known(NPC n)
    {
        var loc = n.currentLocation;
        return n.IsVillager && n.Age != NPC.child && !n.IsInvisible && loc != null &&
            !loc.IsTemporary && !loc.Name.Contains("WarpRoom",StringComparison.OrdinalIgnoreCase) &&
            n.CanSocialize && n.GetData() is { } data &&
            (string.IsNullOrWhiteSpace(data.UnlockConditions) ||
             GameStateQuery.CheckConditions(data.UnlockConditions, loc, Game1.player));
    }

    // Counter staff may stand perfectly still, without an animation or controller.
    private static bool AtCounter(NPC n)
    {
        // Most vanilla counters have dedicated actions. Also recognize data-driven
        // Shop tiles in expansions without assuming every customer works there.
        var loc = n.currentLocation;
        for (int x = n.TilePoint.X-1; x <= n.TilePoint.X+1; x++)
        for (int y = n.TilePoint.Y-1; y <= n.TilePoint.Y+2; y++)
        {
            if (!loc.isTileOnMap(x,y)) continue;
            var action = loc.doesTileHaveProperty(x,y,"Action","Buildings");
            if (action?.StartsWith("Shop ", StringComparison.Ordinal) != true) continue;
            var args = action.Split(' ',StringSplitOptions.RemoveEmptyEntries);
            if (args.Length >= 2 && DataLoader.Shops(Game1.content).TryGetValue(args[1],out var shop)
                && shop.Owners?.Any(o => o.Name == n.Name) == true) return true;
        }
        return false;
    }

    private static bool AtWork(NPC n, string location) => n.shouldPlayRobinHammerAnimation.Value ||
        (n.Name, location) switch
        {
            ("Gus" or "Emily", "Saloon") => true,
            ("Clint", "Blacksmith") or ("Pierre", "SeedShop") or ("Marnie", "AnimalShop") => true,
            ("Robin", "ScienceHouse") or ("Willy", "FishShop") or ("Harvey" or "Maru", "Hospital") => true,
            ("Pam", "BusStop") or ("Sandy", "SandyHouse") or ("Gus", "IslandSouthEast") => true,
            ("Shane" or "Sam" or "Claire" or "Martin" or "Morris" or "MorrisTod", "JojaMart") => true,
            ("Claire" or "Martin", "MovieTheater") or ("Sam", "ArchaeologyHouse") => true,
            ("Marlon" or "MarlonFay" or "Gil", "AdventureGuild" or "Custom_AdventurerGuild") => true,
            ("Sophia", "Custom_BlueMoonVineyard") or ("Andy", "Custom_FairhavenFarm") => true,
            _ => false
        };

    private string Status(NPC n)
    {
        var loc = n.currentLocation;
        if (n.isSleeping.Value) return "sleeping";
        if (AtWork(n,loc.Name) || AtCounter(n)) return "working";
        if (n.netEventActor.Value || loc.currentEvent != null || Game1.isFestival() ||
            !string.IsNullOrEmpty(n.mapBeforeEvent) || (n == Game1.currentSpeaker && Game1.dialogueUp) ||
            n.faceTowardFarmerTimer > 0 || n.shouldPlaySpousePatioAnimation.Value ||
            n.ignoreScheduleToday || n.doingEndOfRouteAnimation.Value || n.goingToDoEndOfRouteAnimation.Value ||
            n.temporaryController != null || n.movementPause > 0 || visits.ContainsKey(n.Name) ||
            !string.IsNullOrEmpty(n.islandScheduleName.Value) ||
            loc.farmers.Any(p => Vector2.DistanceSquared(n.Tile,p.Tile) <= 2))
            return "busy";
        if (n.isMoving() || n.controller != null || n.isMovingOnPathFindPath.Value ||
            n.queuedSchedulePaths.Count > 0 || n.currentScheduleDelay > 0) return "moving";
        if (Saloon.LeavingSoon(n)) return "soon";
        if (loc.Name != "Saloon" && (n.Schedule == null || n.Schedule.Count == 0 ||
            Game1.getLocationFromName(loc.NameOrUniqueName) != loc || !loc.characters.Contains(n)))
            return "busy";
        return "free";
    }

    internal List<Candidate> List(PokerTable table)
    {
        var rows = new List<Candidate>();
        foreach (var n in Utility.getAllCharacters().DistinctBy(n => n.Name))
        {
            if (!Known(n)) continue;
            string state = table.IsInvited(n.Name) ? "invited" : table.IsPresent("n:" + n.Name) ? "seated"
                : table.IsBusted(n.Name) ? "busted" : Status(n);
            var loc = n.currentLocation;
            string place = loc.DisplayName;
            if (string.IsNullOrWhiteSpace(place) || place == loc.Name || place.StartsWith("Custom_",StringComparison.Ordinal))
            {
                if (loc.Name.EndsWith("House",StringComparison.Ordinal) || loc.Name.EndsWith("Room",StringComparison.Ordinal))
                    place = translate("atHome");
                else if (loc.Name.StartsWith("Custom_",StringComparison.Ordinal) || string.IsNullOrWhiteSpace(place))
                    place = translate(loc.IsOutdoors ? "outside" : "indoors");
            }
            rows.Add(new Candidate(n,place,state));
        }
        return rows.OrderBy(r => r.State switch { "invited" => 0, "free" => 1, "seated" => 2, _ => 3 })
            .ThenBy(r => r.Person.currentLocation.Name == "Saloon" ? 0 : 1)
            .ThenBy(r => r.Person.displayName, StringComparer.CurrentCulture).ToList();
    }

    private static bool Open(GameLocation room) => Context.IsMainPlayer && Context.IsWorldReady &&
        Game1.timeOfDay < 2500 && room.currentEvent == null && !Game1.eventUp && Saloon.HasTable(room);

    internal bool Toggle(PokerTable table, NPC n, bool cancel)
    {
        if (!Context.IsMainPlayer || Game1.currentLocation?.Name != "Saloon" ||
            Game1.activeClickableMenu is not TableMenu) return false;
        if (cancel) return table.CancelInvite(n.Name);
        if (Open(Game1.currentLocation) && Known(n) && Status(n) == "free" && table.Invite(n.Name)) return true;
        Declined(n.Name,table.InvitationSlots == 0);
        return false;
    }

    public void Declined(string name, bool full) =>
        notify(Game1.getCharacterFromName(name)?.displayName ?? name, Game1.timeOfDay >= 2500
            ? "closed" : full ? "full" : "unavailable");

    public Arrival TrySeat(string name)
    {
        var n = Game1.getCharacterFromName(name);
        var room = Game1.getLocationFromName("Saloon");
        try
        {
            if (n != null && room != null && Open(room) && Known(n) && Status(n) == "free")
            {
                if (n.currentLocation == room)
                {
                    if (saloon.SeatLocal(room,n)) return Arrival.Local;
                }
                else
                {
                    visits.Add(name,new Visit(n,n.currentLocation,n.Position,n.FacingDirection,
                        Game1.timeOfDay,n.ignoreScheduleToday,n.ScheduleKey));
                    if (saloon.SeatVisitor(room,n))
                    {
                        // Never let a route computed for a different map start in the saloon.
                        n.ignoreScheduleToday = true;
                        RoomChanged = true;
                        return Arrival.Visitor;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            log.Log($"Could not seat {name}: {ex.Message}",LogLevel.Warn);
        }
        if (visits.ContainsKey(name)) Return(name);
        Declined(name,false);
        return Arrival.Unavailable;
    }

    private static bool ScheduleChanged(Visit visit) =>
        visit.ScheduleKey != visit.Npc.ScheduleKey ||
        visit.Npc.Schedule?.Keys.Any(k => k > visit.Start && k <= Game1.timeOfDay) == true;

    public bool HasScheduleChange(string name) =>
        (visits.TryGetValue(name,out var visit) && ScheduleChanged(visit)) ||
        (Game1.getCharacterFromName(name) is { } npc && Saloon.LeavingSoon(npc));

    internal string[] Current(GameLocation room)
    {
        RoomChanged = false;
        return saloon.Villagers(room).Where(name => !returning.Contains(name) &&
            (!visits.TryGetValue(name,out var v) || !ScheduleChanged(v))).ToArray();
    }

    private sealed class Walk
    {
        internal readonly PathFindController Route;
        internal Vector2 Last;
        internal int Stopped;
        internal Walk(PathFindController route, Vector2 position) { Route = route; Last = position; }
    }
    private readonly Dictionary<string, Walk> walks = new(StringComparer.Ordinal);
    private readonly HashSet<string> walkingHome = new(StringComparer.Ordinal);

    private bool StartWalk(Visit visit, GameLocation goal, Point target, int facing)
    {
        var n = visit.Npc;
        var room = n.currentLocation;
        Point door = room.getWarpPointTo("Town",n);
        Stack<Point>? path = null;
        try
        {
            var schedule = n.pathfindToNextScheduleLocation(visit.ScheduleKey ?? "default",
                room.NameOrUniqueName,n.TilePoint.X,n.TilePoint.Y,
                goal.NameOrUniqueName,target.X,target.Y,facing,null,null);
            path = schedule?.route;
        }
        catch (Exception ex)
        {
            log.LogOnce($"No complete route for {n.Name} from the saloon: {ex.Message}",LogLevel.Trace);
        }
        // Some expansion maps are not linked to the schedule graph. In that
        // case let the guest leave via the actual door before transferring.
        if (path == null || path.Count == 0 || path.Last() != target || !path.Contains(door))
        {
            if (door == Point.Zero) return false;
            path = PathFindController.findPathForNPCSchedules(n.TilePoint,door,room,10000,n);
        }
        if (path == null || path.Count == 0) return false;
        var route = new PathFindController(path,n,room)
        {
            finalFacingDirection=facing, nonDestructivePathing=true
        };
        walks[n.Name] = new Walk(route,n.Position);
        n.temporaryController = route;
        return true;
    }

    public void Return(string name, bool walk = false)
    {
        if (walk) walkingHome.Add(name);
        Resume(name, false);
    }

    private void Resume(string name, bool closing)
    {
        if (!visits.TryGetValue(name,out var visit)) return;
        returning.Add(name);
        var npc = visit.Npc;
        saloon.Forget(npc);
        RoomChanged = true;
        try
        {
            bool started = walks.TryGetValue(name,out var trip);
            if (trip != null && npc.temporaryController == trip.Route)
            {
                if (!closing)
                {
                    if (!Game1.shouldTimePass() || Game1.eventUp || npc.netEventActor.Value ||
                        npc.currentLocation?.currentEvent != null || npc.controller != null) return;
                    if (npc.Position != trip.Last) { trip.Last=npc.Position; trip.Stopped=0; }
                    if (++trip.Stopped < 25) return;
                }
                npc.temporaryController = null;
            }
            // Another event or mod may have taken control. Never move an event actor.
            if (npc.netEventActor.Value || npc.currentLocation?.currentEvent != null ||
                npc.controller != null || npc.temporaryController != null) return;
            if (npc.currentLocation?.Name == "Saloon" || started)
            {
                var origin = visit.From;
                var position = visit.Position;
                int facing = visit.Facing;
                var missed = npc.Schedule?.Where(kv => kv.Key > visit.Start && kv.Key <= Game1.timeOfDay)
                    .OrderBy(kv => kv.Key).ToArray();
                if (missed is { Length: > 1 })
                {
                    var stop = missed[^2].Value;
                    origin = Game1.getLocationFromName(stop.targetLocationName) ?? origin;
                    position = stop.targetTile.ToVector2() * 64;
                    facing = stop.facingDirection;
                }
                if (origin.currentEvent != null) return;
                var tile = position / 64;
                var home = new Vector2((int)tile.X,(int)tile.Y);
                bool Free(Vector2 t) => origin.isTileOnMap(t) && origin.isTileOccupiedByFarmer(t) == null &&
                    !origin.characters.Any(other => other != npc && other.TilePoint == t.ToPoint());
                if (!Free(home))
                {
                    var alternative = (from x in Enumerable.Range(-3,7)
                                       from y in Enumerable.Range(-3,7)
                                       let p = home + new Vector2(x,y)
                                       where Free(p) && origin.isTilePassable(p) && !origin.Objects.ContainsKey(p)
                                       orderby x*x+y*y select (Vector2?)p).FirstOrDefault();
                    if (alternative == null) return;
                    position = alternative.Value * 64;
                }
                if (!closing && !started && walkingHome.Contains(name) && Game1.timeOfDay < 2500 &&
                    npc.currentLocation?.Name == "Saloon" && StartWalk(visit,origin,(position/64).ToPoint(),facing))
                    return;
                // A completed walk ends in place. Only use the guarded transfer
                // for a missing/stalled path, a missed appointment or day end.
                if (npc.currentLocation != origin || npc.TilePoint != (position/64).ToPoint())
                {
                    Game1.warpCharacter(npc,origin,position / 64);
                    if (npc.currentLocation != origin) return;
                    npc.Position = position;
                }
                npc.faceDirection(facing);
                npc.ignoreScheduleToday = visit.IgnoreSchedule;
                if (missed is { Length: > 0 }) npc.checkSchedule(missed[^1].Key);
            }
            npc.ignoreScheduleToday = visit.IgnoreSchedule;
            walks.Remove(name);
            walkingHome.Remove(name);
            visits.Remove(name);
            returning.Remove(name);
        }
        catch (Exception ex)
        {
            log.LogOnce($"Could not return {name}: {ex.Message}", LogLevel.Warn);
        }
    }

    internal void RetryReturns()
    {
        foreach (var name in returning.ToArray()) Return(name);
    }

    internal void Clear()
    {
        foreach (var name in visits.Keys.ToArray()) Resume(name,true);
        walks.Clear();
        walkingHome.Clear();
        foreach (var visit in visits.Values) visit.Npc.ignoreScheduleToday = visit.IgnoreSchedule;
        visits.Clear();
        returning.Clear();
        RoomChanged = false;
    }
}
