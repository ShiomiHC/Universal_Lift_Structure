namespace Universal_Lift_Structure;

internal static class ULS_GroupSinkSources
{
    [ULS_ScratchBuffer]
    private static readonly List<Building_LiftController> membersScratch = new List<Building_LiftController>();

    [ULS_ScratchBuffer]
    private static readonly HashSet<IntVec3> cellsScratch = new HashSet<IntVec3>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LoweredRecord> recordsScratch = new List<ULS_LoweredRecord>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> partsScratch = new List<ULS_LiftPart>();

    [ULS_ScratchBuffer]
    private static readonly List<Building> structuresScratch = new List<Building>();

    internal static float MaxStructureSinkPerHiddenUnit(ULS_GroupLiftRun run, float fallback, out int maxDepthCells)
    {
        float result = 0f;
        maxDepthCells = 1;
        run.CollectHeldStructures(structuresScratch);
        foreach (Building structure in structuresScratch)
        {
            if (TryGetStructureSink(run, structure, out float sink, out int depthCells))
            {
                result = Math.Max(result, sink);
                maxDepthCells = Math.Max(maxDepthCells, depthCells);
            }
        }

        structuresScratch.Clear();
        return result > 0f ? result : fallback;
    }

    internal static bool TryGetStructureSink(ULS_GroupLiftRun run, Building structure, out float sinkPerHiddenUnit,
        out int depthCells)
    {
        sinkPerHiddenUnit = 0f;
        depthCells = 1;
        if (!run.TryGetStructureDrawPose(structure, out _, out Rot4 rotation))
        {
            return false;
        }

        depthCells = Math.Max(1, rotation.IsHorizontal ? structure.def.Size.x : structure.def.Size.z);
        if (!run.structureSinkCache.TryGetValue(structure, out sinkPerHiddenUnit))
        {
            ULS_LiftClipRenderer.GetSinkGeometry(structure, rotation, run.DoorOpenPctFor(structure), out _,
                out sinkPerHiddenUnit);
            run.structureSinkCache.Add(structure, sinkPerHiddenUnit);
            StructureSinkMeasureCount++;
        }

        return true;
    }

    internal static int StructureSinkMeasureCount { get; private set; }

    internal static float MaxContentSinkPerHiddenUnit(ULS_GroupLiftRun run)
    {
        run.CollectDrawMembers(membersScratch);
        float result = 0f;
        if (membersScratch.Count == 0)
        {
            return result;
        }

        Map map = membersScratch[0].Map;
        if (run.contentInContainer)
        {
            foreach (Building_LiftController member in membersScratch)
            {
                recordsScratch.Clear();
                ULS_ControllerContainers.RecordsAnchoredAt(map, member.Position, recordsScratch);
                foreach (ULS_LoweredRecord record in recordsScratch)
                {
                    result = Math.Max(result, LoweredSink(map, record.thing, record, ULS_LoweredPlacement.Anchor(record),
                        ULS_LoweredPlacement.Rotation(record)));
                }
            }

            recordsScratch.Clear();
        }
        else
        {
            run.CollectMemberCells(cellsScratch);
            foreach (IntVec3 cell in cellsScratch)
            {
                List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
                for (int i = 0; i < things.Count; i++)
                {
                    Thing thing = things[i];
                    if (thing.Position == cell)
                    {
                        result = Math.Max(result, MapSideSink(map, thing, cellsScratch));
                    }
                }
            }

            cellsScratch.Clear();
        }

        membersScratch.Clear();
        return result;
    }

    internal static float PawnSinkEnvelope(Pawn pawn)
    {
        float result = 0f;
        for (int i = 0; i < 4; i++)
        {
            result = Math.Max(result, PawnSinkPerHiddenUnit(pawn, new Rot4(i)));
        }

        return result;
    }

    internal static int SinkPoseKey(Pawn pawn)
    {
        return pawn.Dead
            ? -1
            : HashCode.Combine((int)pawn.GetPosture(), pawn.Downed, pawn.CurrentBed()?.thingIDNumber ?? 0);
    }

    internal static float PawnSinkPerHiddenUnit(Pawn pawn, Rot4 rot, ULS_LoweredRecord record = null)
    {
        int depth = Math.Max(1, rot.IsHorizontal ? pawn.def.size.x : pawn.def.size.z);
        float top = ULS_LoweredThingWorker.For(pawn).OpaqueTopZ(pawn, rot, record);
        return ULS_LiftClipRenderer.SinkPerHiddenUnitFor(top + depth * 0.5f, depth);
    }

    internal static float BuildingSinkPerHiddenUnit(Map map, Thing thing, IntVec3 rootCell, Rot4 rot,
        in ULS_ContentDrawPose pose)
    {
        ULS_LiftClipRenderer.CollectThingParts(thing, rootCell, rot, pose, ULS_ShaftBounds.Standalone(map), 0f,
            partsScratch);
        if (partsScratch.Count == 0)
        {
            return 0f;
        }

        Rect union = ULS_LiftOverhang.OpaqueUnion(partsScratch, out bool measured);
        partsScratch.Clear();
        if (!measured)
        {
            return 0f;
        }

        CellRect clipRect = ULS_PlatformContentDraw.ClipRect(thing, rootCell, rot);
        float top = ULS_PlatformContentDraw.FootprintCenter(rootCell, rot, thing.def.Size).z + union.yMax;
        return ULS_LiftClipRenderer.SinkPerHiddenUnitFor(top - clipRect.minZ, clipRect.Height);
    }

    private static float LoweredSink(Map map, Thing thing, ULS_LoweredRecord record, IntVec3 rootCell, Rot4 rot)
    {
        switch (ULS_LoweredContents.KindOf(thing))
        {
            case ULS_LoweredKind.Pawn:
                return PawnSinkPerHiddenUnit((Pawn)thing, rot, record);
            case ULS_LoweredKind.Corpse:
                return PawnSinkPerHiddenUnit(((Corpse)thing).InnerPawn, rot, record);
            case ULS_LoweredKind.NonEdificeBuilding:
                return BuildingSinkPerHiddenUnit(map, thing, rootCell, rot, ULS_PlatformContentDraw.PoseOf(record, thing));
            case ULS_LoweredKind.OtherCollectible when thing is Plant:
                return BuildingSinkPerHiddenUnit(map, thing, rootCell, Rot4.North, ULS_PlatformContentDraw.PoseOf(record, thing));
            default:
                return 0f;
        }
    }

    private static float MapSideSink(Map map, Thing thing, HashSet<IntVec3> memberCells)
    {
        switch (ULS_LoweredContents.KindOf(thing))
        {
            case ULS_LoweredKind.Pawn when thing is Pawn { CarriedBy: null } pawn &&
                                          ULS_LoweredContents.WouldCollectDef(thing.def) &&
                                          FootprintInside(thing, memberCells):
                return PawnSinkEnvelope(pawn);
            case ULS_LoweredKind.Corpse when ULS_LoweredContents.WouldCollectDef(thing.def) &&
                                            FootprintInside(thing, memberCells):
                return PawnSinkPerHiddenUnit(((Corpse)thing).InnerPawn, thing.Rotation);
            case ULS_LoweredKind.NonEdificeBuilding when ULS_DrawSuppression.PlatformContentInFlight(thing):
                return BuildingSinkPerHiddenUnit(map, thing, thing.Position, thing.Rotation,
                    ULS_PlatformContentDraw.CapturePose(thing));
            case ULS_LoweredKind.OtherCollectible when thing is Plant && ULS_DrawSuppression.PlatformContentInFlight(thing):
                return BuildingSinkPerHiddenUnit(map, thing, thing.Position, Rot4.North,
                    ULS_PlatformContentDraw.PoseOf(null, thing));
            default:
                return 0f;
        }
    }

    private static bool FootprintInside(Thing thing, HashSet<IntVec3> cells)
    {
        if (!ULS_LoweredContents.IsMultiCell(thing.def))
        {
            return true;
        }

        foreach (IntVec3 cell in thing.OccupiedRect())
        {
            if (!cells.Contains(cell))
            {
                return false;
            }
        }

        return true;
    }
}
