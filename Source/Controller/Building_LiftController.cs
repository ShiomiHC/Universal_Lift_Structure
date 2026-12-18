using System.Text;

namespace Universal_Lift_Structure;

public enum ULS_LiftActionRequest
{
    None,
    Raise,
    Lower
}

internal enum ULS_RestPosition
{
    Raised,
    Lowered
}

internal enum ULS_LiftPhase
{
    Raised,
    Lowered,
    Raising,
    Lowering
}

public partial class Building_LiftController : Building, IPathFindCostProvider, IULS_ListedContentsHost
{
    private ULS_RefreshGate loweredSettleGate;

    private List<IntVec3> loweredLinkMaskOffsets;
    private List<byte> loweredLinkMaskValues;

    private IntVec3 preSwapPosition = IntVec3.Invalid;

    private ULS_ShipContainerCargo shipContainerCargo;

    private ULS_ControllerGroupMapComponent cachedGroupComp;

    private ULS_ControllerGroupMapComponent GroupComp
    {
        get
        {
            cachedGroupComp ??= Map?.GetComponent<ULS_ControllerGroupMapComponent>();
            return cachedGroupComp;
        }
    }

    private int controllerGroupId;

    private OverlayHandle? disabledOverlayHandle;

    internal ULS_LoweredRecord LoweredEdificeRecord =>
        Spawned && Map != null ? ULS_ControllerContainers.EdificeRecordAnchoredAt(Map, Position) : null;

    internal Building CoveringLoweredEdifice
    {
        get
        {
            return Spawned && Map != null
                ? ULS_ControllerContainers.EdificeRecordCovering(Map, Position)?.thing as Building
                : null;
        }
    }

    private void CollectAnchoredRecords(ULS_TrayScope scope, List<ULS_LoweredRecord> outRecords)
    {
        if (Spawned && Map != null)
        {
            ULS_ControllerContainers.RecordsAnchoredAt(Map, Position, scope, outRecords);
        }
    }

    internal Building CoveringEdifice()
    {
        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run != null)
        {
            foreach (Thing thing in run.owner.map.thingGrid.ThingsListAtFast(Position))
            {
                if (thing is Building structure && run.structureRecords.ContainsKey(structure) && run.OnMap(structure))
                {
                    return structure;
                }
            }
        }

        return CoveringLoweredEdifice;
    }

    internal Building LoweredEdifice => LoweredEdificeRecord?.thing as Building;

    public bool HasLoweredEdifice => LoweredEdificeRecord != null;

    internal bool HasLoweredGhostContent
    {
        get
        {
            if (HasLoweredEdifice)
            {
                return true;
            }

            using var _ = new PooledList<ULS_LoweredRecord>(out var anchored);
            CollectAnchoredRecords(ULS_TrayScope.Current, anchored);
            for (int i = 0; i < anchored.Count; i++)
            {
                if (IsGhostContent(anchored[i].thing))
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal bool HasAnyLowered => Spawned && Map != null &&
                                   ULS_ControllerContainers.AnyRecordCovering(Map, Position, ULS_TrayScope.Current);

    internal bool HasAnyLoweredAllTrays => Spawned && Map != null &&
                                           ULS_ControllerContainers.AnyRecordCovering(Map, Position, ULS_TrayScope.All);

    internal Rot4 LoweredRotation => LoweredEdificeRecord is { } record ? RotationOf(record) : Rot4.North;

    internal IntVec3 LoweredAnchor => LoweredEdificeRecord is { } record ? AnchorOf(record) : Position;

    internal IntVec3 AnchorOf(ULS_LoweredRecord record) =>
        record.ParentHolder is IULS_LoweredRecordHost host ? host.AnchorOf(record) : Position;

    internal Rot4 RotationOf(ULS_LoweredRecord record) =>
        record.ParentHolder is IULS_LoweredRecordHost host ? host.RotationOf(record) : record.rotation;

    internal CellRect FootprintOf(ULS_LoweredRecord record) =>
        record.ParentHolder is IULS_LoweredRecordHost host
            ? host.FootprintOf(record)
            : ULS_LoweredPlacement.FootprintAt(record.thing, AnchorOf(record), record.rotation);

    internal CellRect GetLoweredFootprintRect() =>
        LoweredEdificeRecord is { } record ? FootprintOf(record) : CellRect.Empty;

    internal ULS_LoweredRecord RecordFor(Thing thing)
    {
        using var _ = new PooledList<ULS_LoweredRecord>(out var anchored);
        CollectAnchoredRecords(ULS_TrayScope.All, anchored);
        for (int i = 0; i < anchored.Count; i++)
        {
            if (anchored[i].thing == thing)
            {
                return anchored[i];
            }
        }

        return null;
    }

    internal float LoweredMarketValueIgnoreHp
    {
        get
        {
            float total = 0f;

            using var _ = new PooledList<ULS_LoweredRecord>(out var anchored);
            CollectAnchoredRecords(ULS_TrayScope.All, anchored);
            for (int i = 0; i < anchored.Count; i++)
            {
                total += anchored[i].marketValueIgnoreHp;
            }

            return total;
        }
    }

    private ULS_RestPosition restPosition;

    internal float restPlatformDepth = -1f;

    private float carriedSnow;
    private float carriedSand;
    private int coverClosedTick;

    internal void RecordCarriedCover(float snow, float sand, int tick)
    {
        carriedSnow = snow;
        carriedSand = sand;
        coverClosedTick = Math.Max(1, tick);
    }

    internal bool CoverSealed => coverClosedTick > 0;

    internal (float snow, float sand, int closedTick) CarriedCover => (carriedSnow, carriedSand, coverClosedTick);

    private float plateSnow;
    private float plateSand;
    private int coverOpenedTick;

    internal void RecordPlateCover(float snow, float sand, int tick)
    {
        plateSnow = snow;
        plateSand = sand;
        coverOpenedTick = tick;
    }

    internal (float snow, float sand, int openedTick) PlateCover => (plateSnow, plateSand, coverOpenedTick);

    internal void ClearPlateCover()
    {
        plateSnow = 0f;
        plateSand = 0f;
        coverOpenedTick = 0;
    }

    internal (float snow, float sand, int closedTick) TakeCarriedCover()
    {
        (float snow, float sand, int closedTick) carried = (carriedSnow, carriedSand, coverClosedTick);
        carriedSnow = 0f;
        carriedSand = 0f;
        coverClosedTick = 0;
        return carried;
    }

    internal ULS_LiftPhase LiftPhase
    {
        get
        {
            ULS_GroupLiftRun run = AttachedLiftRun;
            if (run != null)
            {
                return run.direction == ULS_LiftDirection.Raising
                    ? ULS_LiftPhase.Raising
                    : ULS_LiftPhase.Lowering;
            }

            return restPosition == ULS_RestPosition.Lowered ? ULS_LiftPhase.Lowered : ULS_LiftPhase.Raised;
        }
    }

    internal void SetRestPosition(ULS_RestPosition position)
    {
        if (restPosition == position)
        {
            return;
        }

        restPosition = position;
        if (Spawned && !InLiftProcess && Current.ProgramState == ProgramState.Playing)
        {
            RefreshPassageFacts();
        }

        InvalidatePassage();
        if (Spawned)
        {
            GroupComp?.NotifyControllerSurfaceChanged();
        }
    }

    internal ULS_RestPosition RestPosition => restPosition;

    public void SyncDisabledOverlay()
    {
        if (!Spawned)
        {
            return;
        }

        Map.overlayDrawer.Disable(this, ref disabledOverlayHandle);
        if (GroupComp?.IsGroupDisabled(controllerGroupId) == true)
        {
            disabledOverlayHandle = Map.overlayDrawer.Enable(this, OverlayTypes.ForbiddenBig);
        }
    }


    public override string GetInspectString()
    {
        StringBuilder sb = new StringBuilder();
        string baseText = base.GetInspectString();
        if (!baseText.NullOrEmpty())
        {
            sb.Append(baseText);
        }

        ULS_InspectStateLine written = ULS_InspectStateLine.Power;
        if (controllerGroupId >= 1)
        {
            AppendInspectLine(sb, "ULS_Inspect_Group_Number".Translate(controllerGroupId));

            if (GroupComp?.IsGroupDisabled(controllerGroupId) == true)
            {
                AppendInspectLine(sb, "ULS_Reason_Group_Disabled".Translate());
                written |= ULS_InspectStateLine.GroupDisabled;
            }

            ULS_ControllerGroupMapComponent groupComp = GroupComp;
            if (groupComp != null && groupComp.Intents.HasPendingIntent(controllerGroupId))
            {
                ULS_LiftActionRequest pending = groupComp.Intents.GetWantedLiftAction(controllerGroupId);
                string direction = groupComp.Intents.HasPendingTraySwitch(controllerGroupId)
                    ? "ULS_Inspect_Operation_TraySwitch".Translate()
                    : pending == ULS_LiftActionRequest.Raise
                    ? "ULS_Gizmo_Group_Raise".Translate()
                    : "ULS_Gizmo_Group_Lower".Translate();
                AppendInspectLine(sb, "ULS_Inspect_Operation_Pending".Translate(direction));
            }

            if (GroupComp != null)
            {
                if (!IsGizmoCacheValid)
                {
                    RefreshGizmoCache();
                }

                AppendLiftAnomalyInspectLines(sb, written);
            }
        }

        AppendPowerInspectLine(sb);

        if (IsLiftHeld)
        {
            Thing blocker = GroupComp?.LiftContent.FindFirstRaiseBlocker(this);
            AppendInspectLine(sb, blocker != null
                ? "ULS_Inspect_Position_RaiseBlocked".Translate(blocker.LabelShort)
                : "ULS_Inspect_Position_RaiseBlockedUnnamed".Translate());
        }

        AppendPositionInspectLine(sb);
        AppendTrayInspectLines(sb);

        return sb.ToString();
    }

    private void AppendPositionInspectLine(StringBuilder sb)
    {
        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run == null)
        {
            if (restPosition == ULS_RestPosition.Lowered)
            {
                AppendInspectLine(sb, ULS_ListedContents.InspectSummary(this) is { } lowered
                    ? "ULS_Inspect_Position_LoweredWith".Translate(lowered)
                    : "ULS_Inspect_Position_Lowered".Translate());
            }
            else
            {
                AppendInspectLine(sb, "ULS_Inspect_Position_Raised".Translate());
            }

            return;
        }

        int now = Find.TickManager.TicksGame;
        bool raising = run.direction == ULS_LiftDirection.Raising;
        bool paused = IsLiftFrozen || IsLiftHeld;
        if (run.InPillarSegment(now))
        {
            string pillarKey = raising
                ? paused ? "ULS_Inspect_Position_PillarRaisingPaused" : "ULS_Inspect_Position_PillarRaising"
                : paused ? "ULS_Inspect_Position_PillarLoweringPaused" : "ULS_Inspect_Position_PillarLowering";
            AppendInspectLine(sb, pillarKey.Translate());
            return;
        }

        if (run.InCoverSegment(now))
        {
            string coverKey = raising
                ? paused ? "ULS_Inspect_Position_CoverOpeningPaused" : "ULS_Inspect_Position_CoverOpening"
                : paused ? "ULS_Inspect_Position_CoverClosingPaused" : "ULS_Inspect_Position_CoverClosing";
            AppendInspectLine(sb, coverKey.Translate());
            return;
        }

        string key = raising
            ? paused ? "ULS_Inspect_Position_RaisingPaused" : "ULS_Inspect_Position_Raising"
            : paused ? "ULS_Inspect_Position_LoweringPaused" : "ULS_Inspect_Position_Lowering";
        AppendInspectLine(sb, key.Translate(run.StructureHeight01(now).ToStringPercent()));
    }

    private static void AppendInspectLine(StringBuilder sb, TaggedString line)
    {
        if (sb.Length > 0)
        {
            sb.AppendLine();
        }

        sb.Append(line);
    }

    private void AppendLiftAnomalyInspectLines(StringBuilder sb, ULS_InspectStateLine written)
    {
        string raise = BlockedReason(CachedRaiseVerdict, written);
        string lower = BlockedReason(CachedLowerVerdict, written);
        if (raise != null && raise == lower)
        {
            AppendInspectLine(sb, "ULS_Inspect_Rejected_Lift".Translate(raise));
            return;
        }

        if (raise != null)
        {
            AppendInspectLine(sb, "ULS_Inspect_Rejected_Raise".Translate(raise));
        }

        if (lower != null)
        {
            AppendInspectLine(sb, "ULS_Inspect_Rejected_Lower".Translate(lower));
        }
    }

    private static string BlockedReason(ULS_GroupLiftVerdict verdict, ULS_InspectStateLine written)
    {
        if (verdict is not { ok: false } ||
            IsInspectCovered(ULS_GroupLiftVerdictText.InspectCoveredBy(verdict.reason), written))
        {
            return null;
        }

        string reason = ULS_GroupLiftVerdictText.ReasonText(verdict);
        if (reason.Length == 0)
        {
            return null;
        }

        return verdict.problemCells.Count > 0
            ? "ULS_Inspect_Rejected_ProblemCells".Translate(verdict.problemCells.Count, reason)
            : reason;
    }

    private static bool IsInspectCovered(ULS_InspectStateLine coveredBy, ULS_InspectStateLine written)
    {
        return coveredBy != ULS_InspectStateLine.None && (written & coveredBy) != 0;
    }


    public override void Notify_ColorChanged()
    {
        base.Notify_ColorChanged();
        if (Spawned && !Comp_ULS_ControllerDeck.IsWaterVariant(this))
        {
            Map.mapDrawer.MapMeshDirty(Position, MapMeshFlagDefOf.Terrain);
        }
    }


    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        bool tookOver = false;
        bool reselect = false;
        int replacedGroupId = 0;
        if (!respawningAfterLoad)
        {
            tookOver = TakeOverInPlace(map, out reselect, out replacedGroupId);
        }

        base.SpawnSetup(map, respawningAfterLoad);
        powerOverlaySyncPending = true;

        if (map != null)
        {
            cachedGroupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        }

        if (map != null)
        {
            ULS_ControllerGroupMapComponent groupComp = cachedGroupComp;
            ULS_AutoGroupMapComponent autoComp = map.GetComponent<ULS_AutoGroupMapComponent>();
            if (groupComp != null)
            {
                bool groupIdDeferred = respawningAfterLoad && controllerGroupId < 1;
                bool joinedGroup = false;
                if (groupIdDeferred)
                {
                    ULS_LogText.Report("ULS_Log_Warning_Save_LiftController_GroupIdDeferredOnLoad", map, this, Position,
                        controllerGroupId);
                }
                else if (!respawningAfterLoad)
                {
                    if (controllerGroupId < 1)
                    {
                        int mergeGroupId = ULS_AutoGroupUtility.FindMergeGroupId(map, Position,
                            ULS_AutoGroupUtility.IsAutoController(this), Comp_ULS_ControllerDeck.IsWaterVariant(this), this,
                            replacedGroupId: tookOver ? replacedGroupId : 0);

                        if (mergeGroupId >= 1 && !(tookOver && mergeGroupId == replacedGroupId))
                        {
                            groupComp.Intents.DiscardTraySwitch(mergeGroupId);
                            ULS_GroupTrays.AlignJoiners(map, new List<Building_LiftController> { this }, mergeGroupId);
                        }

                        joinedGroup = mergeGroupId >= 1;
                        controllerGroupId = mergeGroupId >= 1 ? mergeGroupId : groupComp.CreateNewGroupId();
                        InvalidatePassage();

                        if (mergeGroupId >= 1 && !HasAnyLowered &&
                            groupComp.GetGroupRestState(mergeGroupId, out ULS_RestPosition groupRest) ==
                            ULS_GroupRestState.Uniform)
                        {
                            bool raisedFromLowered = RestPosition == ULS_RestPosition.Lowered &&
                                                     groupRest == ULS_RestPosition.Raised;
                            SetRestPosition(groupRest);
                            if (raisedFromLowered)
                            {
                                ResetLoweredPresentation();
                            }

                            this.TryGetComp<Comp_ULS_ControllerDeck>()?.SyncToLoweredState();
                        }
                    }
                }

                if (!groupIdDeferred)
                {
                    groupComp.RegisterOrUpdateController(this);

                    ULS_AutoGroupPathing.DirtyPathingForController(map, this);

                    if (joinedGroup)
                    {
                        ULS_AutoGroupPathing.NotifyPassageChanged(map, controllerGroupId);
                    }
                }

                if (respawningAfterLoad)
                {
                    autoComp?.NotifyAutoGroupsDirty();
                }
                else
                {
                    autoComp?.NotifyGroupMembershipChanged(controllerGroupId);
                }
            }
        }

        if (!respawningAfterLoad && !GravshipPlacementUtility.placingGravship && map != null && HasLegacyLowered)
        {
            ConvertLegacyHere(map);
        }

        if (respawningAfterLoad)
        {
            InvalidateGizmoCache();
        }
        else
        {
            RefreshGizmoCache();
            SyncDisabledOverlay();
        }

        if (tookOver)
        {
            DirtyLoweredGhost();
            if (reselect)
            {
                Find.Selector.Select(this, playSound: false, forceDesignatorDeselect: false);
            }
        }

        if (respawningAfterLoad)
        {
            InvalidatePassage();
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();

        Scribe_Values.Look(ref preSwapPosition, "preSwapPosition", IntVec3.Invalid);
        if (Scribe.mode != LoadSaveMode.Saving || shipContainerCargo is { IsEmpty: false })
        {
            Scribe_Deep.Look(ref shipContainerCargo, "shipContainerCargo", this);
        }

        Scribe_Values.Look(ref controllerGroupId, "controllerGroupId");
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            InvalidatePassage();
        }

        if (Scribe.mode == LoadSaveMode.Saving && InLiftProcess)
        {
            ULS_RestPosition unfinishedLeave =
                ULS_LiftRunDriver.RestForSide(AttachedLiftRun);
            Scribe_Values.Look(ref unfinishedLeave, "restPosition", ULS_RestPosition.Raised);
        }
        else
        {
            Scribe_Values.Look(ref restPosition, "restPosition", ULS_RestPosition.Raised);
        }

        Scribe_Values.Look(ref restPlatformDepth, "restPlatformDepth", -1f);
        Scribe_Values.Look(ref carriedSnow, "carriedSnow");
        Scribe_Values.Look(ref carriedSand, "carriedSand");
        Scribe_Values.Look(ref coverClosedTick, "coverClosedTick");
        Scribe_Values.Look(ref plateSnow, "plateSnow");
        Scribe_Values.Look(ref plateSand, "plateSand");
        Scribe_Values.Look(ref coverOpenedTick, "coverOpenedTick");

        Scribe_Collections.Look(ref loweredLinkMaskOffsets, "loweredLinkMaskOffsets", LookMode.Value);
        Scribe_Collections.Look(ref loweredLinkMaskValues, "storedLinkMaskValues", LookMode.Value);
        ExposeTrayExpansion();
        Scribe_Collections.Look(ref trays, "trays", LookMode.Value);
        Scribe_Values.Look(ref currentTray, "currentTray");

        if (Scribe.mode is LoadSaveMode.LoadingVars or LoadSaveMode.Saving)
        {
            ExposeLegacyContents();
        }

        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            LoadLegacyKeys();
        }

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            if (shipContainerCargo is { IsEmpty: true })
            {
                shipContainerCargo = null;
            }

            MigrateLegacyAfterLoad();

            loweredLinkMaskOffsets ??= new List<IntVec3>();
            loweredLinkMaskValues ??= new List<byte>();

            if (loweredLinkMaskOffsets.Count != loweredLinkMaskValues.Count)
            {
                loweredLinkMaskOffsets.Clear();
                loweredLinkMaskValues.Clear();
            }

            NormalizeTraysAfterLoad();
            NormalizeTrayExpansionAfterLoad();
        }
    }


    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        Map map = Map;
        int groupId = controllerGroupId;
        ULS_ControllerGroupMapComponent groupComp = cachedGroupComp;

        if (map != null)
        {
            map.overlayDrawer.Disable(this, ref disabledOverlayHandle);
            map.overlayDrawer.Disable(this, ref needsPowerOverlayHandle);
        }

        bool leavingForGood = mode != DestroyMode.WillReplace;
        IntVec3 refundCell = Position;
        int refund = leavingForGood && HasTrayExpansion ? TakeTrayMaterials() : 0;

        if (leavingForGood && map != null && Spawned && ReferenceEquals(ULS_LinkedRange.Minifying, this))
        {
            ULS_LinkedRange.HandleUninstall(this);
        }

        if (leavingForGood && InLiftProcess)
        {
            groupComp?.LiftDriver.DetachMemberFromRun(this);
        }

        groupComp?.DeregisterController(this);

        map?.GetComponent<ULS_AutoGroupMapComponent>()?.NotifyGroupMembershipChanged(groupId);

        if (leavingForGood)
        {
            ControllerGroupId = 0;
            ResetTraysForLeave();
        }

        base.DeSpawn(mode);
        PlaceTrayRefund(map, refundCell, refund);
    }


    public override AcceptanceReport DeconstructibleBy(Faction faction)
    {
        if (Spawned)
        {
            ULS_LinkedRange range = ULS_LinkedRange.Compute(this);
            foreach (Building_LiftController member in range.controllers)
            {
                if (member.GetComp<Comp_ULS_ControllerDeck>() is not { } deck)
                {
                    continue;
                }

                foreach (IntVec3 cell in member.OccupiedRect())
                {
                    List<Thing> things = cell.GetThingList(Map);
                    for (int i = 0; i < things.Count; i++)
                    {
                        if (things[i] != member && !IsControllerOrBuild(things[i]) &&
                            deck.LosesSupportAt(Map, things[i], cell))
                        {
                            return "ULS_Message_Deconstruct_Unsupported".Translate(things[i].LabelShort);
                        }
                    }
                }
            }

            if (ULS_LinkedRange.TryFindDeconstructBlock(this, out TaggedString blockReason))
            {
                return blockReason;
            }
        }

        return base.DeconstructibleBy(faction);
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        if (Destroyed)
        {
            return;
        }

        if (shipContainerCargo is { IsEmpty: false })
        {
            shipContainerCargo.DisposeAll();
        }

        shipContainerCargo = null;

        Map map = Map;

        if (map != null && Spawned)
        {
            ULS_AutoGroupPathing.DirtyPathingForControllerLeaving(map, this);
        }

        if (map != null && Spawned)
        {
            if (mode == DestroyMode.KillFinalize)
            {
                ULS_ControllerKillEffects.Play(this, map, ULS_LinkedRange.IsInActiveScope(this));
            }

            if (!ULS_ControllerReplace.IsReplacing(this))
            {
                ULS_LinkedRange.HandleDestroy(this, mode);
            }
        }
        else
        {
            DisposeLegacyOffMap();
        }

        IntVec3 refundCell = Position;
        int refund = Spawned && !ULS_ControllerReplace.IsReplacing(this)
            ? TrayRefund(mode, HasTrayExpansion ? TakeTrayMaterials() : 0) : 0;
        base.Destroy(mode);
        PlaceTrayRefund(map, refundCell, refund, mode);
    }

    public ushort PathFindCostFor(Pawn pawn)
    {
        return ULS_PassageRules.ProviderCostFor(this, pawn);
    }

    public CellRect GetOccupiedRect()
    {
        return this.OccupiedRect();
    }
}
