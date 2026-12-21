namespace Universal_Lift_Structure;

public class PlaceWorker_ULS_LiftController : PlaceWorker
{
    public override AcceptanceReport AllowsPlacing(
        BuildableDef checkingDef,
        IntVec3 loc,
        Rot4 rot,
        Map map,
        Thing thingToIgnore = null,
        Thing thing = null)
    {
        if (map is null)
        {
            return false;
        }

        ThingDef checkingThingDef = checkingDef as ThingDef;

        bool water = checkingThingDef != null && Comp_ULS_ControllerDeck.IsWaterVariantDef(checkingThingDef);

        if (checkingThingDef != null && loc.InBounds(map) &&
            Comp_ULS_ControllerDeck.IsBridgeCell(map, loc, out bool overVacuum))
        {
            if (!water)
            {
                return new AcceptanceReport("ULS_Place_Rejected_OnBridge".Translate());
            }

            if (overVacuum)
            {
                return TerrainRejected(checkingThingDef);
            }
        }

        List<Thing> things = loc.GetThingList(map);
        foreach (var t in things)
        {
            if (t is null || t == thingToIgnore)
            {
                continue;
            }

            if (t is Building_LiftController existing)
            {
                if (thing != null || !ULS_ControllerReplace.CanPairInPlace(checkingThingDef, existing.def))
                {
                    return thing == null && water && !Comp_ULS_ControllerDeck.IsWaterVariantDef(existing.def)
                        ? TerrainRejected(checkingThingDef)
                        : new AcceptanceReport("SpaceAlreadyOccupied".Translate());
                }

                continue;
            }

            ThingDef tDef = t.def;

            if (tDef?.entityDefToBuild is TerrainDef)
            {
                return new AcceptanceReport("ULS_Place_Rejected_FloorPending".Translate());
            }

            if (Building_LiftController.IsControllerDef(tDef?.entityDefToBuild as ThingDef))
            {
                return new AcceptanceReport("SpaceAlreadyOccupied".Translate());
            }
        }

        return true;
    }

    public override void PostPlace(Map map, BuildableDef def, IntVec3 loc, Rot4 rot)
    {
        if (def is ThingDef thingDef &&
            ULS_ControllerReplace.TryGetTarget(map, loc, thingDef, out Building_LiftController old) &&
            ULS_ControllerReplace.StateBlocks(old, out string reasonKey) &&
            reasonKey == ULS_ControllerReplace.LinkedRangeKey)
        {
            Messages.Message("ULS_Message_Replace_BlockedByLinkedRange".Translate(def.label), MessageTypeDefOf.CautionInput,
                historical: false);
        }
    }

    private static AcceptanceReport TerrainRejected(ThingDef def) =>
        new("TerrainCannotSupport_TerrainAffordance".Translate(def, def.GetTerrainAffordanceNeed()).CapitalizeFirst());


    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> TmpPreviewCells = new();

    [ULS_ScratchBuffer]
    private static readonly ULS_LinkedRange TmpLeavingRange = new();

    internal static int CollectMergePreview(Map map, ThingDef def, IntVec3 center, Thing thing, List<IntVec3> into)
    {
        into.Clear();
        Building_LiftController incoming = thing as Building_LiftController;
        List<Building_LiftController> leaving = null;
        if (incoming is { Spawned: true })
        {
            ULS_LinkedRange.ComputeInto(incoming, TmpLeavingRange);
            leaving = TmpLeavingRange.controllers;
        }
        else if (incoming == null && ULS_ControllerReplace.TryGetTarget(map, center, def, out Building_LiftController old))
        {
            incoming = old;
        }

        int mergeGroupId = ULS_AutoGroupUtility.FindMergeGroupId(map, center, ULS_AutoGroupUtility.IsAutoControllerDef(def),
            Comp_ULS_ControllerDeck.IsWaterVariantDef(def), incoming, leaving,
            leaving == null ? incoming?.ControllerGroupId ?? 0 : 0);
        if (mergeGroupId >= 1)
        {
            map.GetComponent<ULS_ControllerGroupMapComponent>().CopyGroupControllerCells(mergeGroupId, into);
            if (leaving != null)
            {
                for (int i = 0; i < leaving.Count; i++)
                {
                    into.Remove(leaving[i].Position);
                }
            }
        }

        TmpLeavingRange.Clear();
        return mergeGroupId;
    }

    public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
    {
        Map map = Find.CurrentMap;
        using var projection = ULS_MapDrawing.Enter?.Invoke(map, false);
        if (!center.InBounds(map))
        {
            return;
        }

        if (UniversalLiftStructureMod.Settings.overlayPowerLink)
        {
            ThingDef controllerDef = def.entityDefToBuild as ThingDef ?? def;
            ULS_ControllerReplace.TryGetTarget(map, center, controllerDef, out Building_LiftController replaced);
            ULS_PowerLinkPreview.DrawForController(map, controllerDef, center, rot, thing ?? replaced);
        }

        if (UniversalLiftStructureMod.Settings.overlayMergePreview)
        {
            CollectMergePreview(map, def, center, thing, TmpPreviewCells);
            if (TmpPreviewCells.Count > 0)
            {
                TmpPreviewCells.Add(center);
                Color outline = ULS_Palette.GroupOutline;
                outline.a = ULS_OverlayDraw.SelectedOutlineAlpha;
                ULS_OverlayDraw.DrawGroupOutline(TmpPreviewCells, outline);
            }

            TmpPreviewCells.Clear();
        }

        if (!UniversalLiftStructureMod.Settings.overlayScanRangePreview || !ULS_AutoGroupUtility.IsAutoControllerDef(def))
        {
            return;
        }

        CompProperties_ULS_AutoGroupMarker props = def.GetCompProperties<CompProperties_ULS_AutoGroupMarker>();
        foreach (IntVec3 cell in ULS_AutoGroupUtility.ScanSquare(map, center, props.maxRadius))
        {
            TmpPreviewCells.Add(cell);
        }

        Color previewColor = ULS_PawnFilters.Resolve(ULS_PawnFilters.DefaultUidFor(ULS_PassageGroupKind.DetectRaise)).color;
        ULS_OverlayDraw.DrawScanBand(TmpPreviewCells, previewColor);
        TmpPreviewCells.Clear();
    }
}
