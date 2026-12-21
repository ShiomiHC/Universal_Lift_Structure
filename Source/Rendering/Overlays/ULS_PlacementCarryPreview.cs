namespace Universal_Lift_Structure;

internal static class ULS_PlacementCarryPreview
{
    private static readonly AccessTools.FieldRef<Designator_Place, Rot4> PlacingRot =
        ULS_VisualBinding.FieldRef<Designator_Place, Rot4>("placingRot",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_PlacementCarry_PlacingRotMissing",
                ULS_LogLocate.VanillaMember("Designator_Place.placingRot")));

    [ULS_ScratchBuffer]
    private static readonly HashSet<IntVec3> TmpSeen = new();

    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> TmpGhostCenters = new();

    private static bool Warns(ThingDef placingDef)
    {
        return UniversalLiftStructureMod.Settings.requireWaterDeckSupport && placingDef != null &&
               !ULS_LoweredContents.WouldCollectDef(placingDef);
    }

    internal static void CollectCarryWarningCells(Map map, ULS_ControllerGroupMapComponent groupComp, List<IntVec3> into)
    {
        into.Clear();
        if (PlacingRot == null || ULS_OverlayLayers.PlacingThingDef() is not { } placingDef || !Warns(placingDef) ||
            groupComp == null)
        {
            return;
        }

        Designator_Place designator = (Designator_Place)Find.DesignatorManager.SelectedDesignator;

        DesignationDragger dragger = Find.DesignatorManager.Dragger;
        if (dragger.Dragging)
        {
            TmpGhostCenters.AddRange(dragger.DragCells);
        }
        else
        {
            TmpGhostCenters.Add(UI.MouseCell());
        }

        Rot4 rot = PlacingRot(designator);
        foreach (IntVec3 center in TmpGhostCenters)
        {
            CollectFootprint(map, placingDef, center, rot, into);
        }

        TmpGhostCenters.Clear();
        TmpSeen.Clear();
    }

    private static void CollectFootprint(Map map, ThingDef placingDef, IntVec3 center, Rot4 rot, List<IntVec3> into)
    {
        foreach (IntVec3 cell in GenAdj.OccupiedRect(center, rot, placingDef.Size))
        {
            if (!cell.InBounds(map) || !TmpSeen.Add(cell) ||
                !ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) ||
                controller.LiftPhase != ULS_LiftPhase.Raised || !Comp_ULS_ControllerDeck.IsWaterVariant(controller))
            {
                continue;
            }

            if (controller.GetComp<Comp_ULS_ControllerDeck>().RemovalBlocks(placingDef, map, cell))
            {
                into.Add(cell);
            }
        }
    }

    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> TmpPlacedCells = new();

    internal static void NotifyPlaced(Designator_Place designator, IntVec3 center)
    {
        Map map = ULS_MapDrawing.MouseMap;
        if (map == null || PlacingRot == null || designator.PlacingDef is not ThingDef placingDef || !Warns(placingDef) ||
            !PlacedAt(map, center, placingDef))
        {
            return;
        }

        CollectFootprint(map, placingDef, center, PlacingRot(designator), TmpPlacedCells);
        bool any = TmpPlacedCells.Count > 0;
        TmpPlacedCells.Clear();
        TmpSeen.Clear();
        if (any)
        {
            Messages.Message("ULS_Message_Placement_Unsupported".Translate(placingDef.label),
                MessageTypeDefOf.CautionInput, historical: false);
        }
    }

    private static bool PlacedAt(Map map, IntVec3 center, ThingDef placingDef)
    {
        List<Thing> things = center.GetThingList(map);
        for (int i = 0; i < things.Count; i++)
        {
            ThingDef def = things[i].def;
            if (def == placingDef || def.entityDefToBuild == placingDef)
            {
                return true;
            }
        }

        return false;
    }
}
