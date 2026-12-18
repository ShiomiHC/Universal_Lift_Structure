namespace Universal_Lift_Structure;

internal sealed class ULS_LiftRunStore
{
    private readonly ULS_ControllerGroupMapComponent groupComp;

    internal ULS_LiftRunStore(ULS_ControllerGroupMapComponent groupComp)
    {
        this.groupComp = groupComp;
    }

    internal readonly Dictionary<int, ULS_GroupLiftRun> liftRunsByGroupId =
        new Dictionary<int, ULS_GroupLiftRun>();

    internal List<ULS_LiftRunSaveRecord> liftRunSaveRecords;

    internal bool liftRunsLoadBound;

    internal ULS_GroupLiftRun TryGetLiftRun(int groupId)
    {
        if (groupId < 1 || !liftRunsByGroupId.TryGetValue(groupId, out ULS_GroupLiftRun run))
        {
            return null;
        }

        return run.settled ? null : run;
    }

    internal Building StructureFor(Building_LiftController holder)
    {
        if (holder == null)
        {
            return null;
        }

        ULS_GroupLiftRun run = holder.AttachedLiftRun;
        return run != null ? run.StructureHeldBy(holder) : holder.LoweredEdifice;
    }

    internal IEnumerable<ULS_GroupLiftRun> InFlightLiftRuns => liftRunsByGroupId.Values;

    internal bool HasAnyLiftRun => liftRunsByGroupId.Count > 0;

    public bool HasActiveLiftInGroup(int groupId)
    {
        return TryGetLiftRun(groupId) != null;
    }

    internal bool IsGroupLiftFrozen(int groupId)
    {
        return TryGetLiftRun(groupId) is { frozen: true };
    }

    internal bool IsGroupRaiseHeld(int groupId)
    {
        return TryGetLiftRun(groupId) is { held: true };
    }

    public bool HasActiveLiftInGroup(int groupId, ULS_LiftActionRequest towards)
    {
        if (towards == ULS_LiftActionRequest.None)
        {
            return false;
        }

        ULS_GroupLiftRun run = TryGetLiftRun(groupId);
        if (run == null)
        {
            return false;
        }

        return (towards == ULS_LiftActionRequest.Raise) == (run.direction == ULS_LiftDirection.Raising);
    }

    internal void ExposeDataLiftRuns()
    {
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            liftRunSaveRecords = SnapshotRuns();
        }

        List<ULS_LiftRunSaveRecord> records = liftRunSaveRecords;
        Scribe_Collections.Look(ref records, "groupLiftRuns", LookMode.Deep);
        liftRunSaveRecords = records;
    }

    private List<ULS_LiftRunSaveRecord> SnapshotRuns()
    {
        if (liftRunsByGroupId.Count == 0)
        {
            return null;
        }

        List<ULS_LiftRunSaveRecord> list = new List<ULS_LiftRunSaveRecord>(liftRunsByGroupId.Count);
        int now = Find.TickManager.TicksGame;
        foreach (ULS_GroupLiftRun run in liftRunsByGroupId.Values)
        {
            if (run.settled)
            {
                continue;
            }

            List<IntVec3> memberCells = new List<IntVec3>();
            foreach (Building_LiftController member in run.members)
            {
                if (member is { Spawned: true })
                {
                    memberCells.Add(member.Position);
                }
            }

            List<ULS_LiftHolderEntry> holderEntries = new List<ULS_LiftHolderEntry>(run.holders.Count);
            foreach (Building_LiftController holder in run.holders)
            {
                Building structure = run.StructureHeldBy(holder);
                if (structure == null)
                {
                    continue;
                }

                run.structureRecords.TryGetValue(structure, out ULS_LiftStructureRecord record);
                holderEntries.Add(new ULS_LiftHolderEntry { holder = holder, structure = structure, record = record });
            }

            list.Add(new ULS_LiftRunSaveRecord
            {
                groupId = run.groupId,
                progress = run.CaptureProgress(now),
                anchorTick = now,
                ticksTotal = run.ticksTotal,
                memberCells = memberCells,
                holderEntries = holderEntries,
            });
        }

        return list.Count > 0 ? list : null;
    }

    internal void RestoreLoadedLiftRuns()
    {
        if (liftRunSaveRecords != null)
        {
            foreach (ULS_LiftRunSaveRecord record in liftRunSaveRecords)
            {
                RestoreRunFromRecord(record);
            }

            liftRunSaveRecords = null;
        }

        groupComp.MigrateLegacyLiftMirrors();
    }

    internal void BindLoadedLiftRuns()
    {
        groupComp.EnsureLoweredSupportAfterLoad();
    }

    private void RestoreRunFromRecord(ULS_LiftRunSaveRecord record)
    {
        if (record.groupId < 1 ||
            record.memberCells is not { Count: > 0 } || TryGetLiftRun(record.groupId) != null)
        {
            return;
        }

        using var _ = new PooledHashSet<Building_LiftController>(out var members);

        foreach (IntVec3 memberCell in record.memberCells)
        {
            if (!ULS_Utility.TryGetControllerAt(groupComp.map, memberCell, out Building_LiftController member))
            {
                ULS_LogText.Report("ULS_Log_Warning_Gameplay_LiftRun_LoadedMemberCellNoController", record.groupId, memberCell);
                continue;
            }

            members.Add(member);
            member.CollectLiftMembers(members);
        }

        if (members.Count == 0)
        {
            return;
        }

        ULS_GroupLiftRun run = new ULS_GroupLiftRun
        {
            owner = groupComp,
            groupId = record.groupId,
            anchorTick = record.anchorTick,
            ticksTotal = Math.Max(1, record.ticksTotal),
        };
        ApplyRunProgress(run, record.progress);

        float wall = run.ticksTotal * (1f - run.pillarFraction01 - run.coverFraction01);
        run.speedFactor = wall > 0f ? run.baseStructureTicks / wall : 1f;
        ULS_LiftRunDriver.RecomputeEndTick(run);

        if (record.holderEntries != null)
        {
            foreach (ULS_LiftHolderEntry entry in record.holderEntries)
            {
                Building_LiftController holder = entry?.holder;
                if (run.OnMap(entry?.structure))
                {
                    continue;
                }

                if (holder == null || holder.Destroyed || !holder.Spawned || holder.Map != groupComp.map ||
                    holder.LoweredEdifice == null)
                {
                    ULS_LogText.Report("ULS_Log_Warning_Internal_LiftRun_LoadedHolderResolveFailed", record.groupId,
                        (object)(holder?.ToStringSafe()) ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_None"));
                    continue;
                }

                if (run.holders.Contains(holder))
                {
                    continue;
                }

                run.holders.Add(holder);
                members.Add(holder);
            }
        }

        run.members.AddRange(members);
        RestoreRunStructures(run, record.holderEntries, reanchorMultiCell: false, warnDropped: true);
        run.SyncExposure(run.anchorTick, null, null);
        run.retryExposed = true;
        groupComp.RenderView.MarkInFlightPending(run);
        liftRunsByGroupId[record.groupId] = run;
        groupComp.RenderView.NotifyLiftRunChanged(run);
        groupComp.LiftDriver.AttachMemberViews(run, loading: true);
    }

    internal static void ApplyRunProgress(ULS_GroupLiftRun run, ULS_LiftRunProgress progress)
    {
        float pillar = progress.pillarFraction01;
        float cover = progress.coverFraction01;
        float coverLiftShare = progress.coverLiftShare01;
        ULS_GroupLiftRun.ClampSegments(ref pillar, ref cover, ref coverLiftShare, run.groupId);
        run.direction = progress.direction;
        run.contentInContainer = progress.contentInContainer;
        run.raised01AtAnchor = Math.Clamp(progress.raised01, 0f, 1f);
        run.baseStructureTicks = Math.Max(1, progress.baseStructureTicks);
        run.floorStructureTicks = Math.Max(1, progress.floorStructureTicks);
        run.pillarFraction01 = pillar;
        run.coverFraction01 = cover;
        run.coverLiftShare01 = coverLiftShare;
        run.frozen = progress.frozen;
        run.held = progress.held && progress.direction == ULS_LiftDirection.Raising;
        run.sinkCurve = progress.sinkCurve;
        run.viewVersion++;
        ULS_LiftRunDriver.OwnerOf(run).LiftDriver.SinkCurveRevision++;
    }

    internal void RestoreRunStructures(ULS_GroupLiftRun run, List<ULS_LiftHolderEntry> entries,
        bool reanchorMultiCell, bool warnDropped)
    {
        if (entries != null)
        {
            using var _ = new PooledHashSet<Building>(out var recordTaken);
            foreach (ULS_LiftHolderEntry entry in entries)
            {
                Building_LiftController holder = entry?.holder;
                Building structure = entry?.structure;
                if (run.InContainer(structure))
                {
                    continue;
                }

                if (holder == null || holder.Destroyed || !holder.Spawned || holder.Map != groupComp.map ||
                    structure == null || structure.Destroyed || !structure.Spawned || structure.Map != groupComp.map)
                {
                    if (warnDropped)
                    {
                        ULS_LogText.Report("ULS_Log_Warning_Gameplay_LiftRun_RestoreHolderResolveFailed", run.groupId,
                            (object)(holder?.ToStringSafe()) ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_None"),
                            (object)(structure?.ToStringSafe()) ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_None"));
                    }

                    continue;
                }

                if (reanchorMultiCell && ULS_LoweredContents.IsMultiCell(structure.def) &&
                    ULS_Utility.TryGetControllerAt(groupComp.map, structure.Position, out Building_LiftController landedAnchor))
                {
                    holder = landedAnchor;
                }

                if (!run.members.Contains(holder))
                {
                    run.members.Add(holder);
                }

                if (!run.holders.Contains(holder))
                {
                    run.holders.Add(holder);
                }

                run.structureByHolder[holder] = structure;
                if (entry.record != null)
                {
                    if (recordTaken.Add(structure))
                    {
                        groupComp.RenderView.MarkInFlightPending(run);
                        run.structureRecords[structure] = entry.record;
                    }
                }
                else
                {
                    ULS_LiftRunDriver.AddStructureRecord(run, structure, structure.Position);
                }
            }
        }

        groupComp.LiftDriver.FillRunStructures(run, null);
        if (entries != null)
        {
            using var _ = new PooledHashSet<Building>(out var overlaid);
            foreach (ULS_LiftHolderEntry entry in entries)
            {
                if (entry?.structure is { } structure && run.InContainer(structure) && entry.record != null &&
                    run.structureRecords.ContainsKey(structure) && overlaid.Add(structure))
                {
                    groupComp.RenderView.MarkInFlightPending(run);
                    run.structureRecords[structure] = entry.record;
                }
            }
        }

        groupComp.RenderView.NotifyLiftRunChanged(run);
    }
}
