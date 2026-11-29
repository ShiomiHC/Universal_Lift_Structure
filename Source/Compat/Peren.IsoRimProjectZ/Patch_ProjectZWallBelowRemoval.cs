using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Universal_Lift_Structure.Compat.WithIsoRimProjectZ;

[HarmonyPatch(typeof(Designator_Deconstruct), nameof(Designator_Deconstruct.CanDesignateThing))]
public static class Patch_Designator_Deconstruct_WallBelow
{
    [HarmonyPostfix]
    public static void Postfix(Thing t, ref AcceptanceReport __result)
    {
        if (__result.Accepted && t.Spawned && ULS_PZ_WallBelow.IsLiftColumn(t.Map, t.Position))
        {
            __result = new AcceptanceReport("ULS_Message_Remove_SupportsLiftController".Translate());
        }
    }
}

[HarmonyPatch(typeof(Designator_Mine), nameof(Designator_Mine.CanDesignateCell))]
public static class Patch_Designator_Mine_WallBelow
{
    [HarmonyPostfix]
    public static void Postfix(Designator_Mine __instance, IntVec3 c, ref AcceptanceReport __result)
    {
        if (__result.Accepted && ULS_PZ_WallBelow.IsLiftColumn(__instance.Map, c))
        {
            __result = new AcceptanceReport("ULS_Message_Remove_SupportsLiftController".Translate());
        }
    }
}

[HarmonyPatch(typeof(Designator_MineVein), nameof(Designator_MineVein.CanDesignateCell))]
public static class Patch_Designator_MineVein_WallBelow
{
    [HarmonyPostfix]
    public static void Postfix(Designator_MineVein __instance, IntVec3 c, ref AcceptanceReport __result)
    {
        if (__result.Accepted && ULS_PZ_WallBelow.IsLiftColumn(__instance.Map, c))
        {
            __result = new AcceptanceReport("ULS_Message_Remove_SupportsLiftController".Translate());
        }
    }
}

[HarmonyPatch(typeof(WorkGiver_Deconstruct), nameof(WorkGiver_Deconstruct.HasJobOnThing))]
public static class Patch_WorkGiver_Deconstruct_WallBelow
{
    [HarmonyPostfix]
    public static void Postfix(Thing t, ref bool __result)
    {
        if (__result && t.Spawned && ULS_PZ_WallBelow.IsLiftColumn(t.Map, t.Position))
        {
            JobFailReason.Is("ULS_Message_Remove_SupportsLiftController".Translate());
            __result = false;
        }
    }
}

[HarmonyPatch(typeof(WorkGiver_Miner), nameof(WorkGiver_Miner.JobOnThing))]
public static class Patch_WorkGiver_Miner_WallBelow
{
    [HarmonyPostfix]
    public static void Postfix(Thing t, ref Job __result)
    {
        if (__result != null && t.Spawned && ULS_PZ_WallBelow.IsLiftColumn(t.Map, t.Position))
        {
            JobFailReason.Is("ULS_Message_Remove_SupportsLiftController".Translate());
            __result = null;
        }
    }
}

[HarmonyPatch(typeof(Building), nameof(Building.Destroy))]
public static class Patch_Building_Destroy_WallBelow
{
    [HarmonyPrefix]
    public static void Prefix(Building __instance, DestroyMode mode, out Building_LiftController __state)
    {
        __state = mode == DestroyMode.KillFinalize && __instance.Spawned && __instance is not Building_LiftController
            ? ULS_PZ_WallBelow.SupportedController(__instance.Map, __instance.Position)
            : null;
    }

    [HarmonyPostfix]
    public static void Postfix(Building_LiftController __state)
    {
        if (__state is { Spawned: true, Destroyed: false })
        {
            __state.Kill();
        }
    }
}
