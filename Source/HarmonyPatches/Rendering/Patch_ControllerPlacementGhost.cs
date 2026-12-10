namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(GhostUtility), nameof(GhostUtility.GhostGraphicFor))]
internal static class Patch_ControllerPlacementGhost
{
    private static readonly Vector2 GhostSize = Vector2.one * (1f + 2f * ULS_ControllerFrame.FrameWidth);

    private static bool Prefix(ThingDef thingDef, Color ghostCol, ref Graphic __result)
    {
        if (!Building_LiftController.IsControllerDef(thingDef))
        {
            return true;
        }

        __result = GraphicDatabase.Get<Graphic_Single>(ULS_Materials.ControllerPlacementGhostPath,
            ShaderDatabase.Transparent, GhostSize, ghostCol);
        return false;
    }
}
