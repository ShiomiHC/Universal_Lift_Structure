namespace Universal_Lift_Structure;

public enum ULS_LiftBlockKind
{
    PowerOff,

    WaterUnsupported,

    OverhangUncovered,

    NonDestroyable,

    ExternalCellCheck
}

public enum ULS_LiftRejectReason
{
    None,

    NoGroup,

    PowerInsufficient,

    MultiCellNeedEveryCell,

    MultiCellCrossGroup,

    GroupDisabled,

    WaterUnsupported,

    NonDestroyableThing,

    OverhangUncovered,

    ExternalCellCheck,
}

public enum ULS_VerdictInFlight
{
    None,
    Same,
    Reverse
}

public sealed class ULS_GroupLiftVerdict
{
    public bool ok;

    public ULS_LiftRejectReason reason;

    public bool lowering;

    public ULS_VerdictInFlight inFlight;

    public bool settled;

    public readonly List<(IntVec3 cell, ULS_LiftBlockKind kind)> problemCells =
        new List<(IntVec3, ULS_LiftBlockKind)>();

    private HashSet<IntVec3> problemCellSet;

    public readonly List<Rect> overhangBands = new List<Rect>();
    public readonly List<Building> overhangOwners = new List<Building>();

    public static ULS_GroupLiftVerdict Ok()
    {
        return new ULS_GroupLiftVerdict { ok = true };
    }

    public static ULS_GroupLiftVerdict Reject(ULS_LiftRejectReason reason)
    {
        return new ULS_GroupLiftVerdict { ok = false, reason = reason };
    }

    public void AddProblemCell(IntVec3 cell, ULS_LiftBlockKind kind)
    {
        problemCellSet ??= new HashSet<IntVec3>();
        if (problemCellSet.Add(cell))
        {
            problemCells.Add((cell, kind));
        }
    }
}

public partial class ULS_ControllerGroupMapComponent
{

    public ULS_GroupLiftVerdict EvaluateCommand(int groupId, ULS_LiftActionRequest direction)
    {
        if (direction is not (ULS_LiftActionRequest.Raise or ULS_LiftActionRequest.Lower))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), direction, ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_LiftCommand_DirectionNotRaiseOrLower"));
        }

        bool lowering = direction == ULS_LiftActionRequest.Lower;
        ULS_GroupLiftVerdict verdict = EvaluateCommandCore(groupId, lowering);
        verdict.lowering = lowering;
        return verdict;
    }

    internal ULS_GroupLiftVerdict EvaluateGroupLevel(int groupId)
    {
        ULS_GroupLiftVerdict verdict = EvaluateGroupIdentity(groupId, out ULS_ReadOnlyListView<IntVec3> cells);
        if (verdict.ok)
        {
            CheckGroupPower(cells, verdict);
        }

        return verdict;
    }

    internal ULS_GroupLiftVerdict EvaluateGroupIdentity(int groupId)
    {
        return EvaluateGroupIdentity(groupId, out _);
    }

    private ULS_GroupLiftVerdict EvaluateGroupIdentity(int groupId, out ULS_ReadOnlyListView<IntVec3> cells)
    {
        cells = default;
        if (map == null || groupId < 1 ||
            !TryGetGroupControllerCells(groupId, out cells) || cells is not { Count: > 0 })
        {
            return ULS_GroupLiftVerdict.Reject(ULS_LiftRejectReason.NoGroup);
        }

        if (IsGroupDisabled(groupId))
        {
            return ULS_GroupLiftVerdict.Reject(ULS_LiftRejectReason.GroupDisabled);
        }

        return ULS_GroupLiftVerdict.Ok();
    }

    private ULS_GroupLiftVerdict EvaluateCommandCore(int groupId, bool lowering)
    {
        ULS_GroupLiftVerdict verdict = EvaluateGroupIdentity(groupId, out ULS_ReadOnlyListView<IntVec3> cells);
        if (!verdict.ok)
        {
            return verdict;
        }

        ULS_GroupLiftRun run = TryGetLiftRun(groupId);
        if (run != null)
        {
            if ((run.direction == ULS_LiftDirection.Lowering) == lowering)
            {
                verdict.inFlight = ULS_VerdictInFlight.Same;
                return verdict;
            }

            verdict.inFlight = ULS_VerdictInFlight.Reverse;
            if (run.frozen)
            {
                CheckGroupPower(cells, verdict);
            }

            return verdict;
        }

        if (!CheckExternalCells(cells, verdict))
        {
            return verdict;
        }

        if (!CheckGroupPower(cells, verdict))
        {
            return verdict;
        }

        using var _1 = new PooledList<IntVec3>(out var rootCells);
        CollectUniqueRootCells(cells, rootCells);
        return lowering
            ? EvaluateLowerTargets(cells, rootCells, groupId, verdict)
            : EvaluateRaiseTargets(rootCells);
    }

    private ULS_GroupLiftVerdict EvaluateRaiseTargets(List<IntVec3> rootCells)
    {
        bool any = false;
        foreach (IntVec3 rootCell in rootCells)
        {
            if (ULS_Utility.TryGetStructureHolderAt(map, rootCell, out Building_LiftController holder)
                    ? holder.LoweredEdifice != null
                    : ULS_Utility.TryGetControllerAt(map, rootCell, out Building_LiftController member) &&
                      member.LiftPhase != ULS_LiftPhase.Raised)
            {
                any = true;
            }
        }

        ULS_GroupLiftVerdict verdict = ULS_GroupLiftVerdict.Ok();
        verdict.settled = !any;
        return verdict;
    }

    private void LogUnexpectedStackConflicts(int groupId, ULS_ReadOnlyListView<IntVec3> cells)
    {
        using var _lc = new PooledHashSet<IntVec3>(out var lowerCells);
        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController lowering) &&
                lowering.LiftPhase == ULS_LiftPhase.Raised)
            {
                foreach (IntVec3 covered in lowering.OccupiedRect())
                {
                    lowerCells.Add(covered);
                }
            }
        }

        if (lowerCells.Count == 0)
        {
            return;
        }

        using var _lt = new PooledList<Thing>(out var structures);
        using var _ls = new PooledHashSet<Thing>(out var seen);
        foreach (IntVec3 cell in lowerCells)
        {
            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (seen.Add(thing) && ULS_LoweredContents.IsStructure(thing) &&
                    ULS_LoweredContents.ShouldCollect(thing, lowerCells, null))
                {
                    structures.Add(thing);
                }
            }
        }

        using var _lo = new PooledList<(IntVec3 cell, int index)>(out var occupied);
        for (int i = 0; i < structures.Count; i++)
        {
            foreach (IntVec3 cell in structures[i].OccupiedRect())
            {
                occupied.Add((cell, i));
            }
        }

        occupied.Sort(static (a, b) => a.cell.x != b.cell.x ? a.cell.x.CompareTo(b.cell.x)
            : a.cell.z != b.cell.z ? a.cell.z.CompareTo(b.cell.z)
            : a.index.CompareTo(b.index));
        int firstA = int.MaxValue, firstB = int.MaxValue;
        for (int start = 0; start < occupied.Count;)
        {
            int end = start + 1;
            while (end < occupied.Count && occupied[end].cell == occupied[start].cell)
            {
                end++;
            }

            for (int p = start; p < end; p++)
            {
                int i = occupied[p].index;
                for (int q = p + 1; q < end; q++)
                {
                    int j = occupied[q].index;
                    if ((i < firstA || i == firstA && j < firstB) && Wipes(structures[i], structures[j]))
                    {
                        firstA = i;
                        firstB = j;
                    }
                }
            }

            start = end;
        }

        if (firstA != int.MaxValue)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_LiftCommand_StackConflict", groupId, structures[firstA].LabelCap,
                structures[firstB].LabelCap);
        }

        static bool Wipes(Thing a, Thing b) => GenSpawn.SpawningWipes(a.def, b.def) || GenSpawn.SpawningWipes(b.def, a.def);
    }

    private ULS_GroupLiftVerdict EvaluateLowerTargets(ULS_ReadOnlyListView<IntVec3> cells, List<IntVec3> rootCells, int groupId,
        ULS_GroupLiftVerdict verdict)
    {
        using var _ld = new PooledHashSet<IntVec3>(out var lowerCells);
        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController lowering) &&
                lowering.LiftPhase == ULS_LiftPhase.Raised)
            {
                foreach (IntVec3 covered in lowering.OccupiedRect())
                {
                    lowerCells.Add(covered);
                }
            }
        }

        using var _lt = new PooledList<Thing>(out var collected);
        using var _ls = new PooledHashSet<Thing>(out var seen);
        foreach (IntVec3 cell in lowerCells)
        {
            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (seen.Add(things[i]) && ULS_LoweredContents.ShouldCollect(things[i], lowerCells, null))
                {
                    collected.Add(things[i]);
                }
            }
        }

        if (UniversalLiftStructureMod.Settings is not { allowLowerNonDestroyable: true })
        {
            for (int i = 0; i < collected.Count; i++)
            {
                if (!collected[i].def.destroyable && ULS_LoweredContents.IsStructure(collected[i]))
                {
                    foreach (IntVec3 cell in collected[i].OccupiedRect())
                    {
                        verdict.AddProblemCell(cell, ULS_LiftBlockKind.NonDestroyable);
                    }
                }
            }

            if (verdict.problemCells.Count > 0)
            {
                verdict.ok = false;
                verdict.reason = ULS_LiftRejectReason.NonDestroyableThing;
                return verdict;
            }
        }

        bool any = false;
        foreach (IntVec3 rootCell in rootCells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, rootCell, out Building_LiftController controller))
            {
                continue;
            }

            if (controller.LiftPhase != ULS_LiftPhase.Raised)
            {
                continue;
            }

            any = true;
            Building edifice = map.edificeGrid[rootCell];
            if (edifice == null || !ULS_LoweredContents.WouldCollectDef(edifice.def))
            {
                continue;
            }

            if (ULS_LoweredContents.IsMultiCell(edifice.def))
            {
                if (!CheckMultiCellLowerable(edifice, out ULS_LiftRejectReason multiCellReason))
                {
                    return ULS_GroupLiftVerdict.Reject(multiCellReason);
                }
            }
        }

        if (UniversalLiftStructureMod.Settings.requireOverhangSupport)
        {
            using var _oe = new PooledHashSet<Building>(out var overhangSeen);
            foreach (IntVec3 rootCell in rootCells)
            {
                if (!ULS_Utility.TryGetControllerAt(map, rootCell, out Building_LiftController controller) ||
                    controller.LiftPhase != ULS_LiftPhase.Raised)
                {
                    continue;
                }

                Building edifice = map.edificeGrid[rootCell];
                if (edifice == null || !ULS_LoweredContents.WouldCollectDef(edifice.def) || edifice is Frame ||
                    !overhangSeen.Add(edifice))
                {
                    continue;
                }

                if (!ULS_LiftOverhang.CollectUncovered(edifice, Building_LiftController.StandingRotation(edifice, map),
                        edifice.Position, ULS_ShaftBounds.ForVerdict(map, groupId), overhangCellsScratch,
                        overhangBandsScratch))
                {
                    continue;
                }

                foreach (IntVec3 cell in overhangCellsScratch)
                {
                    verdict.AddProblemCell(cell, ULS_LiftBlockKind.OverhangUncovered);
                }

                verdict.overhangBands.AddRange(overhangBandsScratch);
                for (int i = 0; i < overhangBandsScratch.Count; i++)
                {
                    verdict.overhangOwners.Add(edifice);
                }
            }

            if (verdict.overhangBands.Count > 0)
            {
                verdict.ok = false;
                verdict.reason = ULS_LiftRejectReason.OverhangUncovered;
                return verdict;
            }
        }

        bool checkWaterSupport = UniversalLiftStructureMod.Settings.requireWaterDeckSupport;
        foreach (IntVec3 cell in cells)
        {
            if (!checkWaterSupport ||
                !ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) ||
                controller.LiftPhase != ULS_LiftPhase.Raised || !Comp_ULS_ControllerDeck.IsWaterVariant(controller))
            {
                continue;
            }

            Comp_ULS_ControllerDeck deck = controller.GetComp<Comp_ULS_ControllerDeck>();
            bool blocked = false;
            foreach (Thing thing in cell.GetThingList(map))
            {
                if (thing == controller || collected.Contains(thing))
                {
                    continue;
                }

                if (deck.RemovalBlocks(thing, map, cell))
                {
                    blocked = true;
                    break;
                }
            }

            if (blocked)
            {
                verdict.AddProblemCell(cell, ULS_LiftBlockKind.WaterUnsupported);
            }
        }

        if (verdict.problemCells.Count > 0)
        {
            verdict.ok = false;
            verdict.reason = ULS_LiftRejectReason.WaterUnsupported;
            return verdict;
        }

        verdict.settled = !any;
        return verdict;
    }

    private bool CheckMultiCellLowerable(Building building, out ULS_LiftRejectReason reason)
    {
        reason = ULS_LiftRejectReason.None;

        if (ULS_Utility.IsMultiCellBuildingCrossGroup(map, building))
        {
            reason = ULS_LiftRejectReason.MultiCellCrossGroup;
            return false;
        }

        foreach (IntVec3 cell in GenAdj.OccupiedRect(building.Position, building.Rotation,
                     building.def.size))
        {
            if (!cell.InBounds(map) || !ULS_Utility.TryGetControllerAt(map, cell, out _))
            {
                reason = ULS_LiftRejectReason.MultiCellNeedEveryCell;
                return false;
            }
        }

        return true;
    }

    private bool RejectOccupiedLowerTargets(int groupId, List<Building> structures)
    {
        for (int i = 0; i < structures.Count; i++)
        {
            foreach (IntVec3 cell in structures[i].OccupiedRect())
            {
                if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
                {
                    continue;
                }

                Building lowered = controller.CoveringLoweredEdifice ?? controller.LoweredEdifice as Building;
                if (lowered == null && controller.LiftPhase == ULS_LiftPhase.Raised)
                {
                    continue;
                }

                ULS_LogText.Report("ULS_Log_Error_Gameplay_LiftCommand_LowerTargetOccupied", groupId, structures[i].LabelCap, cell,
                    controller.LiftPhase, (object)lowered?.LabelCap.ToString() ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_None"));
                RevokeLowerAuthorization(groupId);
                return true;
            }
        }

        return false;
    }

    private bool CheckExternalCells(ULS_ReadOnlyListView<IntVec3> cells, ULS_GroupLiftVerdict verdict)
    {
        ULS_ExternalCellCheck check = ULS_LiftCompatHooks.ExternalCellCheck;
        if (check == null)
        {
            return true;
        }

        foreach (IntVec3 cell in cells)
        {
            if (check.Blocked(map, cell))
            {
                verdict.AddProblemCell(cell, ULS_LiftBlockKind.ExternalCellCheck);
            }
        }

        if (verdict.problemCells.Count == 0)
        {
            return true;
        }

        verdict.ok = false;
        verdict.reason = ULS_LiftRejectReason.ExternalCellCheck;
        return false;
    }

    private bool CheckGroupPower(ULS_ReadOnlyListView<IntVec3> cells, ULS_GroupLiftVerdict verdict)
    {
        bool anyCut = false;
        foreach (IntVec3 cell in cells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) ||
                controller.LiftPowerAvailable)
            {
                continue;
            }

            anyCut = true;
            verdict.AddProblemCell(cell, ULS_LiftBlockKind.PowerOff);
        }

        if (!anyCut)
        {
            return true;
        }

        verdict.ok = false;
        verdict.reason = ULS_LiftRejectReason.PowerInsufficient;
        return false;
    }

    internal void CollectUniqueRootCells(ULS_ReadOnlyListView<IntVec3> cells, List<IntVec3> outRootCells)
    {
        using var _ = new PooledHashSet<IntVec3>(out var seen);
        foreach (IntVec3 cell in cells)
        {
            if (seen.Add(cell))
            {
                outRootCells.Add(cell);
            }
        }
    }

    public bool TryRaiseGroup(int groupId, bool showMessage)
    {
        return TryRaiseGroupWithVerdict(groupId, showMessage, out _);
    }

    internal bool TryRaiseGroupWithVerdict(int groupId, bool showMessage, out ULS_GroupLiftVerdict rejectVerdict)
    {
        if (!TryAcceptCommand(groupId, ULS_LiftActionRequest.Raise, showMessage, out rejectVerdict,
                out bool handled, out bool reversed))
        {
            return false;
        }

        if (handled)
        {
            if (reversed && showMessage)
            {
                ReportRaiseHoldPreview(groupId);
            }

            return true;
        }

        if (!TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return false;
        }

        using var _1 = new PooledList<IntVec3>(out var rootCells);
        CollectUniqueRootCells(cells, rootCells);

        List<Building_LiftController> holders = new List<Building_LiftController>();
        using var _2 = new PooledHashSet<Building_LiftController>(out var memberSet);
        int baseTotal = 0;
        int floorTotal = 0;
        float platformHeight = 0f;

        foreach (IntVec3 rootCell in rootCells)
        {
            if (ULS_Utility.TryGetControllerAt(map, rootCell, out Building_LiftController supportHolder) &&
                supportHolder.HasAnyLowered)
            {
                supportHolder.EnsureLoweredSupported(map);
            }

            if (!ULS_Utility.TryGetStructureHolderAt(map, rootCell, out Building_LiftController holder))
            {
                if (ULS_Utility.TryGetControllerAt(map, rootCell, out Building_LiftController member) &&
                    member.LiftPhase != ULS_LiftPhase.Raised)
                {
                    memberSet.Add(member);
                }

                continue;
            }

            Thing loweredThing = holder.LoweredEdifice;
            if (loweredThing == null)
            {
                continue;
            }

            holders.Add(holder);
            baseTotal = Math.Max(baseTotal, Building_LiftController.CalculateLiftTicks(loweredThing));
            floorTotal = Math.Max(floorTotal, Building_LiftController.CalculateLiftFloorTicks(loweredThing));
            platformHeight = MathF.Max(platformHeight, ULS_LiftDuration.PlatformHeight(loweredThing));
            holder.CollectLiftMembers(memberSet);
        }

        if (memberSet.Count == 0)
        {
            LogCommitFailure(groupId, ULS_LiftDirection.Raising, IntVec3.Invalid, null, ULS_LogText.Format("ULS_Log_Frag_LiftCommand_NoMembers"));
            return false;
        }

        if (platformHeight <= 0f)
        {
            platformHeight = ULS_LiftDuration.DefaultPlatformHeight;
        }

        baseTotal = Math.Max(baseTotal, ULS_LiftDuration.PlatformTicks(platformHeight));
        if (floorTotal <= 0)
        {
            floorTotal = ULS_LiftDuration.DefaultFloorTicks;
        }

        baseTotal = Math.Max(baseTotal, floorTotal);

        List<Building_LiftController> members = new List<Building_LiftController>(memberSet);
        if (BeginRun(groupId, ULS_LiftDirection.Raising, baseTotal, floorTotal, holders, members) == null)
        {
            return false;
        }

        if (showMessage)
        {
            ReportRaiseHoldPreview(groupId);
        }

        return true;
    }

    public bool TryLowerGroup(int groupId, bool showMessage)
    {
        return TryLowerGroupWithVerdict(groupId, showMessage, out _);
    }

    internal bool TryLowerGroupWithVerdict(int groupId, bool showMessage, out ULS_GroupLiftVerdict rejectVerdict)
    {
        if (!TryAcceptCommand(groupId, ULS_LiftActionRequest.Lower, showMessage, out rejectVerdict,
                out bool handled, out _))
        {
            return false;
        }

        if (handled)
        {
            return true;
        }

        if (!TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return false;
        }

        using var _1 = new PooledList<IntVec3>(out var rootCells);
        CollectUniqueRootCells(cells, rootCells);
        LogUnexpectedStackConflicts(groupId, cells);

        using var _2 = new PooledList<Building>(out var structures);
        using var _3 = new PooledHashSet<Building>(out var structuresSeen);
        using var _4 = new PooledHashSet<Building_LiftController>(out var nonStructureMembers);
        using var _4b = new PooledHashSet<Building_LiftController>(out var structureMembers);

        foreach (IntVec3 rootCell in rootCells)
        {
            if (!ULS_Utility.TryGetControllerAt(map, rootCell, out Building_LiftController controller) ||
                controller.LiftPhase != ULS_LiftPhase.Raised)
            {
                continue;
            }

            Building edifice = map.edificeGrid[rootCell];
            if (edifice == null || !ULS_LoweredContents.WouldCollectDef(edifice.def))
            {
                nonStructureMembers.Add(controller);
                continue;
            }

            structureMembers.Add(controller);
            if (structuresSeen.Add(edifice))
            {
                structures.Add(edifice);
            }
        }

        if (RejectOccupiedLowerTargets(groupId, structures))
        {
            return false;
        }

        for (int i = 0; i < structures.Count; i++)
        {
            Building structure = structures[i];
            Building_LiftController.SyncSingleDoorRotation(structure, map);
            if (ULS_Utility.TryGetControllerAt(map, structure.Position, out Building_LiftController atAnchor))
            {
                atAnchor.CacheLoweredLinkMaskForBuilding(structure, map);
            }
        }

        List<Building_LiftController> holders = new List<Building_LiftController>();
        using var _5 = new PooledHashSet<Building_LiftController>(out var memberSet);
        using var _6 = new PooledList<(Building_LiftController holder, Building structure)>(out var mapStructures);
        int baseTotal = 0;
        int floorTotal = 0;
        float platformHeight = 0f;

        for (int i = 0; i < structures.Count; i++)
        {
            Building structure = structures[i];
            baseTotal = Math.Max(baseTotal, Building_LiftController.CalculateLiftTicks(structure));
            floorTotal = Math.Max(floorTotal, Building_LiftController.CalculateLiftFloorTicks(structure));
            platformHeight = MathF.Max(platformHeight, ULS_LiftDuration.PlatformHeight(structure));

            if (!ULS_Utility.TryGetControllerAt(map, structure.Position, out Building_LiftController holder))
            {
                continue;
            }

            holders.Add(holder);
            memberSet.Add(holder);
            mapStructures.Add((holder, structure));
        }

        foreach (Building_LiftController coveredMember in structureMembers)
        {
            memberSet.Add(coveredMember);
        }

        foreach (Building_LiftController nonStructureMember in nonStructureMembers)
        {
            memberSet.Add(nonStructureMember);
        }

        if (memberSet.Count == 0)
        {
            LogCommitFailure(groupId, ULS_LiftDirection.Lowering, IntVec3.Invalid, null, ULS_LogText.Format("ULS_Log_Frag_LiftCommand_NoMembers"));
            return false;
        }

        if (platformHeight <= 0f)
        {
            platformHeight = ULS_LiftDuration.DefaultPlatformHeight;
        }

        baseTotal = Math.Max(baseTotal, ULS_LiftDuration.PlatformTicks(platformHeight));
        if (floorTotal <= 0)
        {
            floorTotal = ULS_LiftDuration.DefaultFloorTicks;
        }

        baseTotal = Math.Max(baseTotal, floorTotal);

        List<Building_LiftController> members = new List<Building_LiftController>(memberSet);
        if (BeginRun(groupId, ULS_LiftDirection.Lowering, baseTotal, floorTotal, holders, members,
                mapStructures) != null)
        {
            return true;
        }

        LogCommitFailure(groupId, ULS_LiftDirection.Lowering, IntVec3.Invalid, null, ULS_LogText.Format("ULS_Log_Frag_LiftCommand_BeginRunRejected"));
        return false;
    }

    internal void CollectRaiseHoldPreview(int groupId, List<(IntVec3 cell, Thing blocker)> outHits)
    {
        if (!TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return;
        }

        using var _ = new PooledList<IntVec3>(out var rootCells);
        CollectUniqueRootCells(cells, rootCells);
        foreach (IntVec3 rootCell in rootCells)
        {
            if (ULS_Utility.TryGetControllerAt(map, rootCell, out Building_LiftController controller) &&
                controller.HasAnyLowered)
            {
                Building structure = StructureFor(controller);
                ULS_LandingConflict.CollectFootprintHits(map, controller,
                    ULS_LandingConflict.PawnsBlock(controller, structure), outHits);
            }
        }
    }

    internal void ReportRaiseMayHold((IntVec3 cell, Thing blocker) firstHit)
    {
        Messages.Message("ULS_Message_Lift_RaiseIncomplete".Translate(firstHit.blocker.LabelCap.ToString()),
            new LookTargets(new[] { new TargetInfo(firstHit.cell, map) }), MessageTypeDefOf.CautionInput,
            historical: false);
    }

    private void ReportRaiseHoldPreview(int groupId)
    {
        TmpRaiseHoldHits.Clear();
        CollectRaiseHoldPreview(groupId, TmpRaiseHoldHits);
        if (TmpRaiseHoldHits.Count > 0)
        {
            ReportRaiseMayHold(TmpRaiseHoldHits[0]);
        }

        TmpRaiseHoldHits.Clear();
    }

    [ULS_ScratchBuffer]
    private static readonly List<(IntVec3 cell, Thing blocker)> TmpRaiseHoldHits = new();

    private bool TryAcceptCommand(int groupId, ULS_LiftActionRequest direction, bool showMessage,
        out ULS_GroupLiftVerdict rejectVerdict, out bool handled, out bool reversed)
    {
        rejectVerdict = null;
        handled = false;
        reversed = false;
        ULS_GroupLiftVerdict verdict = EvaluateCommand(groupId, direction);
        if (!verdict.ok)
        {
            rejectVerdict = verdict;
            if (showMessage)
            {
                ReportVerdict(groupId, verdict);
            }

            return false;
        }

        switch (verdict.inFlight)
        {
            case ULS_VerdictInFlight.Same:
                handled = true;
                return true;
            case ULS_VerdictInFlight.Reverse:
                handled = true;
                reversed = ReverseCommandedRun(groupId);
                return reversed;
            default:
                handled = verdict.settled;
                return true;
        }
    }

    private bool ReverseCommandedRun(int groupId)
    {
        return ReverseRun(TryGetLiftRun(groupId));
    }

    private void LogCommitFailure(int groupId, ULS_LiftDirection direction, IntVec3 rootCell, Thing structure,
        string failPoint)
    {
        ULS_LogText.Report("ULS_Log_Error_Gameplay_LiftCommand_CommitFailed", groupId,
            direction == ULS_LiftDirection.Lowering
                ? ULS_LogText.Term("ULS_Gizmo_Group_Lower")
                : ULS_LogText.Term("ULS_Gizmo_Group_Raise"),
            rootCell,
            (object)(structure?.LabelCap.ToString()) ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_None"),
            failPoint);
    }

    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> overhangCellsScratch = new List<IntVec3>();

    [ULS_ScratchBuffer]
    private static readonly List<Rect> overhangBandsScratch = new List<Rect>();

    internal void ReportVerdict(int groupId, ULS_GroupLiftVerdict verdict)
    {
        Building_LiftController.MessageRejectAtGroup(map, groupId,
            verdict.lowering ? "ULS_Message_Lift_LowerRejected" : "ULS_Message_Lift_RaiseRejected",
            ULS_GroupLiftVerdictText.ReasonText(verdict));
    }
}

public static class ULS_GroupLiftVerdictText
{
    private const int NoGroupShownOnceKey = 0x554C5347;

    public static string ReasonText(ULS_GroupLiftVerdict verdict)
    {
        if (verdict.reason == ULS_LiftRejectReason.NoGroup)
        {
            ULS_LogText.ReportOnce("ULS_Log_Error_Gameplay_LiftCommand_NoGroupShown", NoGroupShownOnceKey);
            return string.Empty;
        }

        return ReasonKey(verdict.reason).Translate();
    }

    public static string ReasonKey(ULS_LiftRejectReason reason)
    {
        return reason switch
        {
            ULS_LiftRejectReason.None or ULS_LiftRejectReason.NoGroup => throw new ArgumentOutOfRangeException(nameof(reason), reason, ULS_LogText.ThrowText("ULS_Log_Throw_Visual_LiftCommand_OkHasNoReason")),
            ULS_LiftRejectReason.PowerInsufficient => "ULS_Reason_Group_PowerInsufficient",
            ULS_LiftRejectReason.MultiCellCrossGroup => "ULS_Reason_Group_MultiCellCrossGroup",
            ULS_LiftRejectReason.MultiCellNeedEveryCell => "ULS_Reason_Group_MultiCellNeedControllerEveryCell",
            ULS_LiftRejectReason.GroupDisabled => "ULS_Reason_Group_Disabled",
            ULS_LiftRejectReason.WaterUnsupported => "ULS_Reason_Group_Unsupported",
            ULS_LiftRejectReason.OverhangUncovered => "ULS_Reason_Group_Overhang",
            ULS_LiftRejectReason.NonDestroyableThing => "ULS_Reason_Group_NonDestroyable",
            ULS_LiftRejectReason.ExternalCellCheck => ULS_LiftCompatHooks.RequireExternalCellCheck().ReasonKey
        };
    }

    public static ULS_InspectStateLine InspectCoveredBy(ULS_LiftRejectReason reason)
    {
        return reason switch
        {
            ULS_LiftRejectReason.None => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.NoGroup => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.PowerInsufficient => ULS_InspectStateLine.Power,
            ULS_LiftRejectReason.MultiCellNeedEveryCell => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.MultiCellCrossGroup => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.GroupDisabled => ULS_InspectStateLine.GroupDisabled,
            ULS_LiftRejectReason.WaterUnsupported => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.NonDestroyableThing => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.OverhangUncovered => ULS_InspectStateLine.None,
            ULS_LiftRejectReason.ExternalCellCheck => ULS_InspectStateLine.None
        };
    }
}

[Flags]
public enum ULS_InspectStateLine
{
    None = 0,
    GroupDisabled = 2,
    Power = 4
}
