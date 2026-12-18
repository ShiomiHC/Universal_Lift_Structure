namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    public static bool IsControllerDef(ThingDef def) => def?.thingClass == typeof(Building_LiftController);

    public static bool IsControllerOrBuildDef(ThingDef def) =>
        IsControllerDef(def) || def?.entityDefToBuild is ThingDef built && IsControllerDef(built);

    public static bool IsControllerOrBuild(Thing t) => t is Building_LiftController || IsControllerOrBuildDef(t.def);

    internal static void MessageReject(string key, LookTargets lookTargets, params NamedArgument[] args)
    {
        if (MessagesRepeatAvoider.MessageShowAllowed(key, 1f))
        {
            Messages.Message(
                key.Translate(args),
                lookTargets,
                MessageTypeDefOf.RejectInput,
                historical: false);
        }
    }

    internal static void MessageRejectAtGroup(Map map, int groupId, string key, params NamedArgument[] args)
    {
        ULS_ControllerGroupMapComponent groupComp = map?.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null || !groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return;
        }

        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController member))
            {
                MessageReject(key, member, args);
                return;
            }
        }
    }

    internal static void DestroyOnMapStructure(Map map, Thing structure)
    {
        if (structure == null || structure.Destroyed)
        {
            return;
        }

        if (map != null && structure.Spawned)
        {
            GenLeaving.DoLeavingsFor(structure, map, DestroyMode.Deconstruct);
        }

        ULS_Utility.DestroyForced(structure, DestroyMode.Vanish);
    }

    internal bool EnsureLoweredSupported(Map map)
    {
        if (map == null || !HasAnyLoweredAllTrays || BeingTransportedOnGravship)
        {
            return true;
        }

        bool edificeKept = true;
        using var _ = new PooledList<ULS_LoweredRecord>(out var records);
        CollectLoweredBuildingRecords(ULS_TrayScope.All, records);
        for (int i = 0; i < records.Count; i++)
        {
            ULS_LoweredRecord record = records[i];
            if (IsSupported(map, FootprintOf(record), controllerGroupId))
            {
                continue;
            }

            ULS_LogText.Report("ULS_Log_Error_Loss_LiftController_LoweredBuildingUnsupported", record.thing.LabelCap,
                Position);

            edificeKept &= record != LoweredEdificeRecord;
            DisposeRecord(record, map);
        }

        return edificeKept;
    }

    private static bool IsSupported(Map map, CellRect footprint, int groupId)
    {
        foreach (IntVec3 cell in footprint)
        {
            if (!cell.InBounds(map) || !ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController under) ||
                under.ControllerGroupId != groupId)
            {
                return false;
            }
        }

        return true;
    }

    internal void CollectLiftMembers(HashSet<Building_LiftController> outResult)
    {
        outResult.Add(this);
    }
}
