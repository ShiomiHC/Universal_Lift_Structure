namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Thing), nameof(Thing.GetGizmos))]
public static class Patch_Thing_GetGizmos
{
    private const float PawnToggleOrder = 1f;

    public static void Postfix(Thing __instance, ref IEnumerable<Gizmo> __result)
    {
        if (!ULS_Utility.ShowsLiftToggleOn(__instance))
        {
            return;
        }

        if (!ULS_Utility.TryGetAnyControllerUnderThing(__instance, out Building_LiftController controller, out _)
            || ULS_AutoGroupUtility.IsAutoController(controller))
        {
            return;
        }

        Command_Action toggleCommand = Building_LiftController.BuildLiftToggleGizmo(controller);
        if (__instance is Pawn)
        {
            toggleCommand.Order = PawnToggleOrder;
        }

        __result = Append(__result, toggleCommand);
    }

    private static IEnumerable<Gizmo> Append(IEnumerable<Gizmo> source, Gizmo extra)
    {
        foreach (Gizmo gizmo in source)
        {
            yield return gizmo;
        }

        yield return extra;
    }
}
