namespace Universal_Lift_Structure;

[ULS_PresentationPatch]
[HarmonyPatch(typeof(BuildingsDamageSectionLayerUtility), "DifferentAt",
    new[] { typeof(Building), typeof(int), typeof(int) })]
internal static class Patch_BuildingsDamage_DifferentAt
{
    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(BuildingsDamageSectionLayerUtility), "DifferentAt",
                new[] { typeof(Building), typeof(int), typeof(int) }) == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_LiftCracks_DifferentAtMissing",
                ULS_LogLocate.VanillaMember("BuildingsDamageSectionLayerUtility.DifferentAt"));
            return false;
        }

        return true;
    }

    private static void Postfix(Building __0, int __1, int __2, ref bool __result)
    {
        if (__result && ULS_CrackPrinting.Selecting(__0) &&
            ULS_CrackPrinting.Contained(__0.Map, new IntVec3(__1, 0, __2), __0.def, false) != null)
        {
            __result = false;
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(BuildingsDamageSectionLayerUtility), "SameAndDamagedAt",
    new[] { typeof(Building), typeof(int), typeof(int) })]
internal static class Patch_BuildingsDamage_SameAndDamagedAt
{
    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(BuildingsDamageSectionLayerUtility), "SameAndDamagedAt",
                new[] { typeof(Building), typeof(int), typeof(int) }) == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_LiftCracks_SameAndDamagedAtMissing",
                ULS_LogLocate.VanillaMember("BuildingsDamageSectionLayerUtility.SameAndDamagedAt"));
            return false;
        }

        return true;
    }

    private static void Postfix(Building __0, int __1, int __2, ref bool __result)
    {
        if (!__result && ULS_CrackPrinting.Selecting(__0) &&
            ULS_CrackPrinting.Contained(__0.Map, new IntVec3(__1, 0, __2), __0.def, true) != null)
        {
            __result = true;
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(BuildingsDamageSectionLayerUtility), "Notify_BuildingHitPointsChanged",
    new[] { typeof(Building), typeof(int) })]
internal static class Patch_BuildingsDamage_Notify_BuildingHitPointsChanged
{
    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(BuildingsDamageSectionLayerUtility), "Notify_BuildingHitPointsChanged",
                new[] { typeof(Building), typeof(int) }) == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_LiftCracks_BuildingHitPointsChangedMissing",
                ULS_LogLocate.VanillaMember("BuildingsDamageSectionLayerUtility.Notify_BuildingHitPointsChanged"));
            return false;
        }

        return true;
    }

    private static void Postfix(Building __0, int __1)
    {
        if (__0.HitPoints != __1 && __0.MapHeld?.GetComponent<ULS_ControllerGroupMapComponent>() is { } groups &&
            groups.LiftRuns.HasAnyLiftRun)
        {
            groups.RenderView.CellIndex.Report(CellRect.SingleCell(__0.Position), ULS_CellChangeKind.Cracks);
        }
    }
}
