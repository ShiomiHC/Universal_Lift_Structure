using Verse.Sound;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Hediff_Labor), nameof(Hediff_Labor.GetGizmos))]
internal static class Patch_LoweredLaborGizmo
{
    private static void Postfix(Hediff_Labor __instance, ref IEnumerable<Gizmo> __result)
    {
        if (!__instance.pawn.Spawned && ULS_LoweredPresence.InComponentContainer(__instance.pawn))
        {
            __result = __result.Where(gizmo => gizmo is not Command_Ritual);
        }
    }
}

[HarmonyPatch(typeof(RestUtility), nameof(RestUtility.FindPatientBedFor))]
internal static class Patch_LoweredPatientBed
{
    private static bool Prefix(Pawn pawn, ref Building_Bed __result)
    {
        if (pawn.Spawned || !ULS_LoweredPresence.InComponentContainer(pawn))
        {
            return true;
        }

        __result = null;
        return false;
    }
}

[HarmonyPatch(typeof(SlaveRebellionUtility), nameof(SlaveRebellionUtility.GetAnySlaveRebellionExplanation))]
internal static class Patch_LoweredSlaveRebellionTip
{
    private static bool Prefix(ref Pawn pawn, ref string __result)
    {
        if (pawn.Spawned || !ULS_LoweredPresence.InComponentContainer(pawn))
        {
            return true;
        }

        pawn = pawn.MapHeld.mapPawns.SlavesOfColonySpawned.FirstOrDefault();
        if (pawn != null)
        {
            return true;
        }

        __result = "";
        return false;
    }
}

[HarmonyPatch(typeof(ITab_Pawn_Gear), "InterfaceDrop")]
internal static class Patch_LoweredInventoryDrop
{
    private static bool Prefix(Thing t)
    {
        if (t.def.destroyOnDrop || t.ParentHolder is not Pawn_InventoryTracker ||
            !ULS_LoweredNewThings.TryGetContainer(t, out Thing_ULS_ControllerContainer container))
        {
            return true;
        }

        IntVec3 cell = t.PositionHeld;
        Map map = t.MapHeld;
        if (ULS_LoweredNewThings.PutIn(t, container, cell, map, ULS_LoweredNewThings.StowedTrayOf(t), out _))
        {
            t.def.soundDrop?.PlayOneShot(new TargetInfo(cell, map));
        }

        return false;
    }
}
