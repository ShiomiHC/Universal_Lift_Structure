using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch]
public static class Patch_RoofDesignation
{
    [ThreadStatic] private static int buildSideDepth;

    [ThreadStatic] private static bool reportBuildRoofFailure;

    private static bool vanillaWarnedInDrag;

    [ULS_ScratchBuffer]
    private static readonly HashSet<IntVec3> plannedByDrag = new HashSet<IntVec3>();

    [HarmonyPatch(typeof(AutoBuildRoofAreaSetter), "TryGenerateAreaNow")]
    [HarmonyPrefix]
    public static bool AutoBuildRoof_Prefix(Room room)
    {
        buildSideDepth++;
        return !ULS_DoorwayShape.IsDoorway(room);
    }

    [HarmonyPatch(typeof(AutoBuildRoofAreaSetter), "TryGenerateAreaNow")]
    [HarmonyFinalizer]
    public static void AutoBuildRoof_Finalizer()
    {
        buildSideDepth--;
    }

    [HarmonyPatch(typeof(WorkGiver_BuildRoof), nameof(WorkGiver_BuildRoof.HasJobOnCell))]
    [HarmonyPrefix]
    public static void BuildRoofJob_Prefix(bool forced)
    {
        buildSideDepth++;
        reportBuildRoofFailure = forced;
    }

    [HarmonyPatch(typeof(WorkGiver_BuildRoof), nameof(WorkGiver_BuildRoof.HasJobOnCell))]
    [HarmonyFinalizer]
    public static void BuildRoofJob_Finalizer()
    {
        buildSideDepth--;
        reportBuildRoofFailure = false;
    }

    [HarmonyPatch(typeof(JobDriver_BuildRoof), "DoEffect")]
    [HarmonyPrefix]
    public static void BuildRoofEffect_Prefix()
    {
        buildSideDepth++;
    }

    [HarmonyPatch(typeof(JobDriver_BuildRoof), "DoEffect")]
    [HarmonyFinalizer]
    public static void BuildRoofEffect_Finalizer()
    {
        buildSideDepth--;
    }

    [HarmonyPatch(typeof(RoofCollapseUtility), nameof(RoofCollapseUtility.WithinRangeOfRoofHolder))]
    [HarmonyPrefix]
    public static bool WithinRangeOfRoofHolder_Prefix(IntVec3 c, Map map,
        bool assumeNonNoRoofCellsAreRoofed, ref bool __result)
    {
        if (buildSideDepth == 0)
        {
            return true;
        }

        __result = ULS_RoofSupport.WithinRangeOfRoofHolder(c, map, assumeNonNoRoofCellsAreRoofed,
            cell => ULS_RoofSupport.HoldsRoofForBuilding(cell, map));
        if (!__result && reportBuildRoofFailure && ULS_RoofSupport.OnlyLiftStructureSupports(c, map))
        {
            JobFailReason.Is("ULS_Message_Roof_LiftStructureNoSupport".Translate());
        }

        return false;
    }

    [HarmonyPatch(typeof(RoofCollapseUtility), nameof(RoofCollapseUtility.ConnectedToRoofHolder))]
    [HarmonyPrefix]
    public static bool ConnectedToRoofHolder_Prefix(IntVec3 c, Map map, bool assumeRoofAtRoot,
        ref bool __result)
    {
        if (buildSideDepth == 0)
        {
            return true;
        }

        __result = ULS_RoofSupport.ConnectedToRoofHolder(c, map, assumeRoofAtRoot,
            cell => ULS_RoofSupport.HoldsRoofForBuilding(cell, map));
        return false;
    }

    [HarmonyPatch(typeof(Designator_AreaBuildRoof), nameof(Designator_AreaBuildRoof.ShowWarningForCell))]
    [HarmonyPostfix]
    public static void AreaBuildRoofWarning_Postfix(bool __result)
    {
        vanillaWarnedInDrag |= __result;
    }

    [HarmonyPatch(typeof(Designator), nameof(Designator.DesignateMultiCell))]
    [HarmonyPrefix]
    public static void AreaBuildRoofDrag_Prefix()
    {
        vanillaWarnedInDrag = false;
    }

    [HarmonyPatch(typeof(Designator), nameof(Designator.DesignateMultiCell))]
    [HarmonyPostfix]
    public static void AreaBuildRoofDrag_Postfix(Designator __instance, IEnumerable<IntVec3> cells)
    {
        if (__instance is not Designator_AreaBuildRoof || vanillaWarnedInDrag)
        {
            return;
        }

        Map map = __instance.Map;
        if (map == null)
        {
            return;
        }

        foreach (IntVec3 cell in cells)
        {
            if (!cell.InBounds(map) || !map.areaManager.BuildRoof[cell] ||
                !ULS_RoofSupport.OnlyLiftStructureSupports(cell, map))
            {
                continue;
            }

            Messages.Message("ULS_Message_Roof_LiftStructureNoSupport".Translate(), new TargetInfo(cell, map),
                MessageTypeDefOf.CautionInput, historical: false);
            return;
        }
    }

    [HarmonyPatch(typeof(Designator), nameof(Designator.DrawMouseAttachments))]
    [HarmonyPostfix]
    public static void AreaBuildRoofMouse_Postfix(Designator __instance)
    {
        if (__instance is not Designator_AreaBuildRoof)
        {
            return;
        }

        Map map = ULS_MapDrawing.MouseMap;
        if (map == null)
        {
            return;
        }

        IntVec3 mouseCell = UI.MouseCell();
        plannedByDrag.Clear();
        DesignationDragger dragger = Find.DesignatorManager.Dragger;
        if (dragger.Dragging)
        {
            foreach (IntVec3 cell in dragger.DragCells)
            {
                if (cell.InHorDistOf(mouseCell, RoofCollapseUtility.RoofMaxSupportDistance))
                {
                    plannedByDrag.Add(cell);
                }
            }
        }

        bool stuck = ULS_RoofSupport.OnlyLiftStructureSupports(mouseCell, map, plannedByDrag);
        plannedByDrag.Clear();
        if (!stuck)
        {
            return;
        }

        GenUI.DrawMouseAttachment(null, "ULS_Message_Roof_LiftStructureNoSupport".Translate(), textColor: Color.red);
    }
}
