using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewHoldem.Core;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Pathfinding;
using xTile;

namespace StardewHoldem;

internal sealed class Saloon
{
    internal const string Action = "st2eam.StardewHoldem_Play";
    private readonly IModHelper helper;
    private readonly IMonitor log;
    private readonly Func<bool> enabled;
    internal Saloon(IModHelper helper, IMonitor log, Func<bool> enabled)
    {
        this.helper = helper;
        this.log = log;
        this.enabled = enabled;
        helper.Events.Content.AssetRequested += Patch;
    }

    private void Patch(object? sender, AssetRequestedEventArgs e)
    {
        if (!enabled()) return;
        if (e.NameWithoutLocale.IsEquivalentTo("Characters/schedules/Sam"))
        {
            e.Edit(asset =>
            {
                var schedule = asset.AsDictionary<string, string>().Data;
                foreach (string key in schedule.Keys.ToArray())
                    schedule[key] = Regex.Replace(schedule[key], @"\bSaloon 36 21 3 sam_pool(?=\s|/|$)", "Saloon 36 21 1");
            }, AssetEditPriority.Late);
        }
        if (!e.NameWithoutLocale.IsEquivalentTo("Maps/Saloon")) return;
        e.Edit(asset =>
        {
            var editor = asset.AsMap();
            if (!Matches(editor.Data))
            {
                log.LogOnce("Saloon pool table layout differs. Skipping poker overlay.", LogLevel.Warn);
                return;
            }
            var overlay = helper.ModContent.Load<Map>("assets/Table.tmx");
            editor.PatchMap(overlay, targetArea: new Rectangle(37,19,5,3), patchMode: PatchMapMode.Overlay);
            var layer = editor.Data.GetLayer("Buildings");
            for (int y = 20; y <= 21; y++)
            for (int x = 37; x <= 41; x++)
                layer.Tiles[x,y].Properties["Action"] = Action;
        }, AssetEditPriority.Late);
    }

    internal static bool Matches(Map map)
    {
        for (int y = 0; y < 3; y++)
        {
            var layer = map.GetLayer(y == 0 ? "Front" : "Buildings");
            if (layer == null || layer.LayerWidth < 42 || layer.LayerHeight < 22) return false;
            for (int x = 0; x < 5; x++)
            {
                var t = layer.Tiles[x+37,y+19];
                if (t == null || t.TileIndex != 1415 + x + 32*y || t.Properties.ContainsKey("Action") ||
                    !Path.GetFileNameWithoutExtension(t.TileSheet.ImageSource)
                         .Equals("townInterior", StringComparison.OrdinalIgnoreCase)) return false;
            }
        }
        return true;
    }

    internal static bool HasTable(GameLocation location) =>
        location.Name == "Saloon" && location.doesTileHaveProperty(37,20,"Action","Buildings") == Action;

    // Keep only controllers we own. Yield immediately to a quest, event or schedule.
    private sealed class Trip
    {
        public Point Origin, Goal;
        public int Direction;
        public bool Returning, Visiting;
        public PathFindController? Route;
    }
    private readonly Dictionary<NPC, Trip> trips = new();
    private static readonly Point[] Spots =
    {
        new(36,21), new(42,21), new(38,19), new(40,19), new(37,22), new(41,22), new(37,19), new(41,19)
    };

    // The vanilla schedule ignores temporary seating when it routes villagers to
    // their destinations. Keep those tiles free even before the villager arrives.
    private Dictionary<Point, HashSet<string>>? scheduled;
    private static Dictionary<Point, HashSet<string>> ReservedSpots()
    {
        var result = new Dictionary<Point, HashSet<string>>();
        foreach (var npc in Utility.getAllCharacters())
        {
            if (npc.Schedule == null) continue;
            foreach (var stop in npc.Schedule.Values)
            {
                if (stop.targetLocationName != "Saloon" || !Spots.Contains(stop.targetTile)) continue;
                if (!result.TryGetValue(stop.targetTile, out var names))
                    result.Add(stop.targetTile, names = new(StringComparer.Ordinal));
                names.Add(npc.Name);
            }
        }
        return result;
    }

    private static int Minutes(int hhmm) => hhmm / 100 * 60 + hhmm % 100;
    internal static bool LeavingSoon(NPC n) => n.Schedule != null &&
        n.Schedule.Keys.Any(k => k > Game1.timeOfDay && Minutes(k) - Minutes(Game1.timeOfDay) <= 30);

    internal static bool Busy(NPC n) =>
        n.controller != null || n.netEventActor.Value || n.doingEndOfRouteAnimation.Value ||
        n.goingToDoEndOfRouteAnimation.Value || n.isMovingOnPathFindPath.Value;

    private static bool Direct(NPC n, Trip trip, Point destination, int facing)
    {
        if (n.TilePoint == destination) { n.faceDirection(facing); return true; }
        // The ordinary NPC controller constructor clears marriage and route dialogue.
        // Route explicitly so conversation and the villager's schedule remain intact.
        var path = PathFindController.findPath(n.TilePoint, destination,
            PathFindController.isAtEndPoint, n.currentLocation, n, 1000);
        if (path == null || path.Count == 0) return false;
        if (!trip.Returning && path.Any(point => n.currentLocation.isTileOccupiedByFarmer(point.ToVector2()) != null))
            return false;
        var route = new PathFindController(path, n.currentLocation, n, destination)
        {
            finalFacingDirection = facing, nonDestructivePathing = true
        };
        trip.Route = route;
        n.temporaryController = route;
        return true;
    }

    private void Release(NPC n, Trip trip)
    {
        if (trip.Route != null && n.temporaryController == trip.Route) n.temporaryController = null;
        trips.Remove(n);
    }

    public void Clear()
    {
        scheduled = null;
        foreach (var pair in trips.ToArray()) Release(pair.Key, pair.Value);
    }

    internal string[] Villagers(GameLocation room) => room.characters
        .Where(n => n.IsVillager && n.Age != NPC.child && !n.IsInvisible && !n.isSleeping.Value
            && (n.Name is not ("Gus" or "Emily") || trips.GetValueOrDefault(n)?.Visiting == true)
            && !Busy(n) && !LeavingSoon(n)
            && (trips.ContainsKey(n) || (n.temporaryController == null && !n.isMoving())))
        .Select(n => n.Name).Distinct().ToArray();

    public void Position(GameLocation room, IEnumerable<Seat> occupants)
    {
        var seated = occupants.Where(s => s.Bot).Select(s => s.Name).ToHashSet();
        foreach (var (n, trip) in trips.ToArray())
        {
            if (n.currentLocation != room || Busy(n) ||
                (n.temporaryController != null && n.temporaryController != trip.Route))
            {
                Release(n, trip);
                continue;
            }
            if (trip.Returning)
            {
                if (n.temporaryController == null) Release(n,trip);
                continue;
            }
            if (seated.Contains(n.Name) && !LeavingSoon(n) && n.temporaryController == null && n.TilePoint != trip.Goal)
                SeatVillager(room,n,trip);
            // Hold the physical seat through the goodbye. Busy above still yields
            // immediately if the game takes control for a schedule or event.
            if (!seated.Contains(n.Name))
            {
                if (n.temporaryController == trip.Route) n.temporaryController = null;
                trip.Returning = true;
                if (!Direct(n, trip, trip.Origin, trip.Direction) || n.TilePoint == trip.Origin)
                    Release(n, trip);
            }
        }
        foreach (var npc in room.characters)
        {
            if (!seated.Contains(npc.Name) || trips.ContainsKey(npc) || Busy(npc) ||
                npc.temporaryController != null || npc.isMoving() || LeavingSoon(npc)) continue;
            SeatVillager(room,npc,new Trip { Origin = npc.TilePoint, Direction = npc.FacingDirection });
        }
    }

    internal void Forget(NPC npc)
    {
        if (trips.TryGetValue(npc, out var trip)) Release(npc, trip);
    }

    internal bool SeatLocal(GameLocation room, NPC npc) =>
        !trips.ContainsKey(npc) && SeatVillager(room, npc,
            new Trip { Origin = npc.TilePoint, Direction = npc.FacingDirection });

    private IEnumerable<Point> AvailableSpots(GameLocation room, NPC npc)
    {
        scheduled ??= ReservedSpots();
        foreach (var spot in Spots.OrderBy(s => Vector2.DistanceSquared(s.ToVector2(),npc.Tile)))
        {
            // Sam's Friday stop can still be in transit if schedules were reloaded.
            if (spot == new Point(36,21) && npc.Name != "Sam") continue;
            if (scheduled.TryGetValue(spot, out var owners) && !owners.Contains(npc.Name)) continue;
            if (trips.Any(p => p.Key != npc && p.Value.Goal == spot)) continue;
            if ((npc.currentLocation != room || npc.TilePoint != spot) && (!room.isTilePassable(spot.ToVector2()) ||
                room.isTileOccupiedByFarmer(spot.ToVector2()) != null ||
                room.characters.Any(other => other != npc && other.TilePoint == spot))) continue;
            yield return spot;
        }
    }

    private static int Facing(Point spot) =>
        spot.X < 37 ? 1 : spot.X > 41 ? 3 : spot.Y == 19 ? 2 : 0;

    internal bool SeatVisitor(GameLocation room, NPC npc)
    {
        foreach (var spot in AvailableSpots(room, npc))
        {
            Game1.warpCharacter(npc, room, spot.ToVector2());
            if (npc.currentLocation != room || npc.TilePoint != spot || !room.characters.Contains(npc)) return false;
            npc.faceDirection(Facing(spot));
            trips[npc] = new Trip { Origin = spot, Goal = spot, Direction = npc.FacingDirection, Visiting = true };
            return true;
        }
        return false;
    }

    private bool SeatVillager(GameLocation room, NPC npc, Trip t)
    {
        foreach (var spot in AvailableSpots(room,npc))
        {
            if (!Direct(npc,t,spot,Facing(spot))) continue;
            t.Goal = spot;
            trips[npc] = t;
            return true;
        }
        return false;
    }

    internal static Vector2 TableCenter => Game1.GlobalToLocal(Game1.viewport,new Vector2(39*64+32,20*64+8));

    internal static void Draw(SpriteBatch b, TableView state, double time)
    {
        if (state.Phase == Street.Waiting || Game1.eventUp) return;
        var center = TableCenter;
        for (int i = 0; i < state.Players.Length; i++)
        {
            var p = state.Players[i];
            var spot = Spots[i];
            if (p.Id.StartsWith("n:",StringComparison.Ordinal))
            {
                var npc = Game1.currentLocation.characters.FirstOrDefault(n => n.Name == p.Name);
                if (npc != null && Spots.Contains(npc.TilePoint)) spot = npc.TilePoint;
            }
            var v = new Vector2((spot.X-39)*34,(spot.Y-20)*17);
            if (p.Folded) continue;
            var chip = center + v;
            if (i == state.Actor) chip.Y -= 3 + (float)Math.Sin(time * 5) * 3;
            if (state.Phase == Street.Result && state.Pots.Any(pot => pot.Winners.Contains(i)))
                chip = Vector2.Lerp(center,chip,Math.Min(1,(6-(float)state.Seconds)*2));
            for (int j = 0; j < (p.Bet > 0 ? 3 : 1); j++)
            {
                var r = new Rectangle((int)chip.X-7,(int)chip.Y-j*4,14,8);
                b.Draw(Game1.staminaRect,r,Color.SaddleBrown);
                r.Height -= 3;
                b.Draw(Game1.staminaRect,r,i == state.Actor ? Color.Gold : Color.Coral);
                r.Width = 3; r.X += 5;
                b.Draw(Game1.staminaRect,r,Color.Wheat);
            }
        }
    }
}
