namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Designator_Deconstruct), nameof(Designator_Deconstruct.DesignateThing))]
public static class Patch_DeconstructDesignate
{
    public static void Prefix(Thing t)
    {
        if (t is not Building_ULS_ControllerRuin ruin || ruin.Map == null)
        {
            return;
        }

        bool blocked = ruin.IsClearBlocked(out TaggedString reason);
        ruin.SetForceClearConfirmed(blocked);
        if (blocked)
        {
            ULS_DeconstructNoticeBatch.AddRuin(ruin, reason);
        }
    }

    public static void Postfix(Thing t)
    {
        if (t is not Building_LiftController controller || !controller.Spawned)
        {
            return;
        }

        DesignationManager designations = controller.Map.designationManager;
        if (designations.DesignationOn(controller, DesignationDefOf.Deconstruct) == null)
        {
            return;
        }

        ULS_LinkedRange range = ULS_LinkedRange.Compute(controller);
        ULS_DeconstructNoticeBatch.AddStowedRefund(range);
        if (range.Count <= 1)
        {
            return;
        }

        for (int i = 0; i < range.controllers.Count; i++)
        {
            Building_LiftController member = range.controllers[i];
            if (member != controller && designations.DesignationOn(member, DesignationDefOf.Deconstruct) == null)
            {
                designations.AddDesignation(new Designation(member, DesignationDefOf.Deconstruct));
            }
        }

        ULS_DeconstructNoticeBatch.AddLinked(range.controllers, controller);
    }
}

[HarmonyPatch(typeof(Designator_Cancel), nameof(Designator_Cancel.DesignateThing))]
public static class Patch_CancelLinkedDeconstruct
{
    public static void Postfix(Thing t)
    {
        if (t is not Building_LiftController controller || !controller.Spawned)
        {
            return;
        }

        ULS_LinkedRange range = ULS_LinkedRange.Compute(controller);
        if (range.Count <= 1)
        {
            return;
        }

        DesignationManager designations = controller.Map.designationManager;
        for (int i = 0; i < range.controllers.Count; i++)
        {
            Designation designation = designations.DesignationOn(range.controllers[i], DesignationDefOf.Deconstruct);
            if (designation != null)
            {
                designations.RemoveDesignation(designation);
            }
        }
    }
}

[HarmonyPatch(typeof(Designator), "Finalize", typeof(bool))]
public static class Patch_DeconstructFinalizeNotice
{
    public static void Postfix(Designator __instance)
    {
        if (__instance is Designator_Deconstruct or Designator_Uninstall or Designator_Install)
        {
            ULS_DeconstructNoticeBatch.Flush();
        }
    }
}
