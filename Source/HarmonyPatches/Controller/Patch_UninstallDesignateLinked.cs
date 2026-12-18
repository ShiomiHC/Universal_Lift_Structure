namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Designator_Uninstall), nameof(Designator_Uninstall.DesignateThing))]
public static class Patch_UninstallDesignateLinked
{
    public static void Postfix(Thing t)
    {
        if (t is not Building_LiftController controller || !controller.Spawned ||
            controller.Map.designationManager.DesignationOn(controller, DesignationDefOf.Uninstall) == null)
        {
            return;
        }

        ULS_LinkedRange range = ULS_LinkedRange.Compute(controller);
        ULS_DeconstructNoticeBatch.AddStowedRefund(range);
        if (range.Count > 1)
        {
            ULS_DeconstructNoticeBatch.AddLinked(range.controllers, controller);
        }
    }
}

[HarmonyPatch(typeof(Designator_Install), nameof(Designator_Install.DesignateSingleCell))]
public static class Patch_ReinstallDesignateLinked
{
    public static void Postfix()
    {
        if (Find.Selector.SingleSelectedThing is not Building_LiftController { Spawned: true } controller)
        {
            return;
        }

        ULS_LinkedRange range = ULS_LinkedRange.Compute(controller);
        ULS_DeconstructNoticeBatch.AddStowedRefund(range);
        if (range.Count > 1)
        {
            ULS_DeconstructNoticeBatch.AddLinked(range.controllers, controller);
        }
    }
}
