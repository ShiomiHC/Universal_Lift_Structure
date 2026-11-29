namespace Universal_Lift_Structure;

[HarmonyPatch]
internal static class Patch_Building_Door_InTransitFreeze
{
    [HarmonyPatch(typeof(Building_Door), "DoorOpen")]
    [HarmonyPrefix]
    public static bool DoorOpen_Prefix(Building_Door __instance)
    {
        return !InTransitDoor(__instance);
    }

    [HarmonyPatch(typeof(Building_Door), "DoorTryClose")]
    [HarmonyPrefix]
    public static bool DoorTryClose_Prefix(Building_Door __instance)
    {
        return !InTransitDoor(__instance);
    }

    [HarmonyPatch(typeof(Building_JammedDoor), "DoorOpen")]
    [HarmonyPrefix]
    public static bool JammedDoorOpen_Prefix(Building_JammedDoor __instance)
    {
        return !InTransitDoor(__instance);
    }

    [HarmonyPatch(typeof(Building_Door), nameof(Building_Door.WillCloseSoon), MethodType.Getter)]
    [HarmonyPrefix]
    public static bool WillCloseSoon_Prefix(Building_Door __instance, ref bool __result)
    {
        if (!__instance.Open || !InTransitDoor(__instance))
        {
            return true;
        }

        __result = false;
        return false;
    }

    [HarmonyPatch(typeof(Building_Door), nameof(Building_Door.GetGizmos))]
    [HarmonyPostfix]
    public static void GetGizmos_Postfix(Building_Door __instance, ref IEnumerable<Gizmo> __result)
    {
        if (__result == null || !InTransitDoor(__instance))
        {
            return;
        }

        __result = WithoutHoldOpen(__result);
    }

    [HarmonyPatch(typeof(Building_Door), nameof(Building_Door.BlocksPawn))]
    [HarmonyPrefix]
    public static bool BlocksPawn_Prefix(Building_Door __instance, Pawn p, ref bool __result)
    {
        ULS_CellPassage passage = ULS_PassageRules.Evaluate(__instance.Map, __instance.Position);
        if (!passage.inTransitDoor)
        {
            return true;
        }

        __result = passage.ForPawn(p).kind == ULS_PawnPassageKind.Blocked;
        return false;
    }

    private static bool InTransitDoor(Building_Door door)
    {
        return ULS_PassageRules.Evaluate(door.Map, door.Position).inTransitDoor;
    }

    private static IEnumerable<Gizmo> WithoutHoldOpen(IEnumerable<Gizmo> source)
    {
        foreach (Gizmo gizmo in source)
        {
            if (gizmo is Command_Toggle toggle && toggle.icon == TexCommand.HoldOpen)
            {
                continue;
            }

            yield return gizmo;
        }
    }
}
