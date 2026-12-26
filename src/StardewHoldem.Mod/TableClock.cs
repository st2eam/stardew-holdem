using System.Reflection.Emit;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace StardewHoldem;

internal static class TableClock
{
    // Extend only the menu exception. The original pause, festival, event,
    // movement and multiplayer checks in shouldTimePass remain in force.
    internal static void Install(string id) =>
        new Harmony(id).Patch(AccessTools.Method(typeof(Game1),nameof(Game1.shouldTimePass),new[]{typeof(bool)}),
            transpiler:new HarmonyMethod(typeof(TableClock),nameof(AllowTable)));

    private static IClickableMenu? RunningMenu(IClickableMenu menu) =>
        menu is BobberBar or TableMenu ? menu : null;

    private static IEnumerable<CodeInstruction> AllowTable(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var code in instructions)
        {
            if (code.opcode == OpCodes.Isinst && Equals(code.operand,typeof(BobberBar)))
            {
                code.opcode = OpCodes.Call;
                code.operand = AccessTools.Method(typeof(TableClock),nameof(RunningMenu));
            }
            yield return code;
        }
    }

    internal static bool CanFreeze => !Game1.IsMultiplayer && !Context.IsSplitScreen;

    // Keep shouldTimePass true for NPC movement. Only skip the extra clock
    // update for local menus, preserving the fraction of the current interval.
    internal static void Tick(GameTime time, bool freezeTime)
    {
        if (!freezeTime && CanFreeze && Game1.activeClickableMenu is TableMenu &&
            Game1.player.viewingLocation.Value == null && !Game1.HostPaused &&
            !Game1.showingEndOfNightStuff && Game1.shouldTimePass())
            Game1.UpdateGameClock(time);
    }
}
