namespace Universal_Lift_Structure;

[ULS_PresentationPatch]
[HarmonyPatch(typeof(DynamicDrawManager), nameof(DynamicDrawManager.DrawDynamicThings))]
internal static class Patch_DynamicDrawManager_DrawLiftGroups
{
    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(DynamicDrawManager), nameof(DynamicDrawManager.DrawDynamicThings)) == null ||
            AccessTools.Field(typeof(DynamicDrawManager), "map") == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_GroupDraw_EntryMissing", ULS_LogLocate.VanillaMember("DynamicDrawManager.DrawDynamicThings / map"));
            return false;
        }

        ULS_LiftPresentation.groupDrawPatched = true;
        return true;
    }

    private static void Postfix(bool __runOriginal, Map ___map)
    {
        ULS_PlatformContentDraw.DisposeRetiredPrintMeshes();
        if (!__runOriginal || !DebugViewSettings.drawThingsDynamic)
        {
            return;
        }

        Map map = ___map;
        if (map == null || map.Disposed)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null)
        {
            return;
        }

        CellRect viewRect = ULS_GroupLiftDraw.CurrentViewRect(map);
        if (ULS_LiftPresentation.AnimationActive)
        {
            ULS_GroupLiftDraw.DrawRuns(map, groupComp.LiftRuns.InFlightLiftRuns, viewRect);
        }

        ULS_LiftPresenter.ForView(map).DrawSettled(map, groupComp, viewRect);
    }
}
