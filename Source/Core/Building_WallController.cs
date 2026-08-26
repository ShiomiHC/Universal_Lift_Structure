using System.Text;

namespace Universal_Lift_Structure;

public enum ULS_LiftActionRequest
{
    None,
    Raise,
    Lower
}

public partial class Building_WallController : Building, IThingHolder, IPathFindCostProvider
{
    private ThingOwner<Thing> innerContainer;

    internal Rot4 storedRotation = Rot4.North;
    internal IntVec3 storedCell = IntVec3.Invalid;

    // 降下 Linked 图形建筑时缓存连接状态，升起时用于恢复
    private List<IntVec3> storedLinkMaskCells;
    private List<byte> storedLinkMaskValues;

    // 用于 ULS_StatPart_StoredMarketValue 计算控制器整体价值
    private float storedThingMarketValueIgnoreHp;

    // PreSwapMap 时记录绝对位置，PostSwapMap 用于计算刚体变换（旋转 + 平移）
    private IntVec3 preSwapPosition = IntVec3.Invalid;

    // 读档迁移用；运行期真相源见 ULS_ControllerGroupMapComponent 组预期字典。未编组窗口才走成员字段
    private IntVec3 liftActionStartCell = IntVec3.Invalid;
    private ULS_LiftActionRequest wantedLiftAction = ULS_LiftActionRequest.None;

    private ULS_LiftRequestMapComponent cachedLiftRequestComp;
    private ULS_ControllerGroupMapComponent cachedGroupComp;

    private ULS_ControllerGroupMapComponent GroupComp
    {
        get
        {
            cachedGroupComp ??= Map?.GetComponent<ULS_ControllerGroupMapComponent>();
            return cachedGroupComp;
        }
    }

    private bool HasGroupIntentSource => controllerGroupId >= 1 && GroupComp != null;

    // 本组预期非 None 且尚未对齐。对齐后指定与队列自行消失
    public bool LiftActionPending
    {
        get
        {
            if (!HasGroupIntentSource)
            {
                return wantedLiftAction != ULS_LiftActionRequest.None;
            }

            ULS_ControllerGroupMapComponent groupComp = GroupComp;
            return groupComp.GetExpectedLiftAction(controllerGroupId) != ULS_LiftActionRequest.None &&
                   !groupComp.IsGroupAligned(controllerGroupId);
        }
    }

    public ULS_LiftActionRequest WantedLiftAction =>
        HasGroupIntentSource ? GroupComp.GetExpectedLiftAction(controllerGroupId) : wantedLiftAction;

    private IntVec3 EffectiveLowerStartCell
    {
        get
        {
            if (HasGroupIntentSource)
            {
                IntVec3 groupStartCell = GroupComp.GetLowerStartCell(controllerGroupId);
                if (groupStartCell.IsValid)
                {
                    return groupStartCell;
                }
            }

            return liftActionStartCell.IsValid ? liftActionStartCell : Position;
        }
    }

    // Notify_FlickedBy：不清组预期，占用消失后由执行器补升
    public void Notify_FlickedBy(Pawn pawn)
    {
        ULS_LiftActionRequest action = WantedLiftAction;
        if (action == ULS_LiftActionRequest.None)
        {
            return;
        }

        if (action == ULS_LiftActionRequest.Raise)
        {
            TryRaiseGroup(showMessage: true);
        }
        else
        {
            TryLowerGroup(EffectiveLowerStartCell, showMessage: true);
        }

        if (HasGroupIntentSource)
        {
            GroupComp.NotifyGroupIntentIssuedExternally(controllerGroupId);
        }
        else
        {
            liftActionStartCell = IntVec3.Invalid;
            wantedLiftAction = ULS_LiftActionRequest.None;
        }

        UpdateLiftDesignation();
    }

    // 旁路：不走 UpdateLiftDesignation，直接写预期与 Designation
    // 反直觉：Console 模式下会留下「有 Designation、无队列项」的状态
    public void QueueLiftAction(bool isRaise, IntVec3 lowerStartCell)
    {
        ULS_LiftActionRequest action = isRaise ? ULS_LiftActionRequest.Raise : ULS_LiftActionRequest.Lower;
        if (HasGroupIntentSource)
        {
            GroupComp.SetExpectedLiftAction(controllerGroupId, action, lowerStartCell);
        }
        else
        {
            liftActionStartCell = lowerStartCell;
            wantedLiftAction = action;
        }

        if (Map.designationManager.DesignationOn(this, ULS_DesignationDefOf.ULS_FlickLiftStructure) == null)
        {
            Map.designationManager.AddDesignation(new Designation(this, ULS_DesignationDefOf.ULS_FlickLiftStructure));
        }
    }

    // 按当前控制模式把组预期派生成 Designation 与队列。指定只落在组代表身上
    public void UpdateLiftDesignation()
    {
        if (Map == null) return;

        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        LiftControlMode controlMode = settings?.liftControlMode ?? LiftControlMode.Remote;

        if (!HasGroupIntentSource)
        {
            SyncSelfDesignation(controlMode != LiftControlMode.Remote &&
                                wantedLiftAction != ULS_LiftActionRequest.None);
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = GroupComp;

        // 远程点下去就是立刻执行，没有人工环节。组预期留着供补升，只把指定收掉
        if (controlMode == LiftControlMode.Remote)
        {
            groupComp.SyncGroupIntentDesignation(controllerGroupId, needsDesignation: false);
            return;
        }

        bool needsDesignation = LiftActionPending;

        if (controlMode == LiftControlMode.Console)
        {
            ULS_LiftRequestMapComponent mapComp = cachedLiftRequestComp;
            if (mapComp == null)
            {
                needsDesignation = false;
            }
            else
            {
                if (needsDesignation)
                {
                    ULS_LiftActionRequest expected = groupComp.GetExpectedLiftAction(controllerGroupId);
                    ULS_LiftRequestType requestType = expected == ULS_LiftActionRequest.Raise
                        ? ULS_LiftRequestType.RaiseGroup
                        : ULS_LiftRequestType.LowerGroup;
                    IntVec3 startCell = expected == ULS_LiftActionRequest.Lower
                        ? groupComp.GetLowerStartCell(controllerGroupId)
                        : IntVec3.Invalid;
                    mapComp.EnqueueRequest(new ULS_LiftRequest(requestType, this, startCell, controllerGroupId));
                }
                else
                {
                    mapComp.RemoveRequestsForGroup(controllerGroupId);
                }

                // Console 模式下 Designation 的存在完全由全局队列决定
                needsDesignation = mapComp.HasRequestForGroup(controllerGroupId);
            }
        }

        groupComp.SyncGroupIntentDesignation(controllerGroupId, needsDesignation);
    }

    private void SyncSelfDesignation(bool needsDesignation)
    {
        Designation designation = Map.designationManager.DesignationOn(this,
            ULS_DesignationDefOf.ULS_FlickLiftStructure);
        if (needsDesignation && designation == null)
        {
            Map.designationManager.AddDesignation(new Designation(this, ULS_DesignationDefOf.ULS_FlickLiftStructure));
        }
        else if (!needsDesignation && designation != null)
        {
            designation.Delete();
        }
    }

    public void SetWantedLiftAction(ULS_LiftActionRequest action, IntVec3 lowerStartCell)
    {
        if (HasGroupIntentSource)
        {
            wantedLiftAction = ULS_LiftActionRequest.None;
            GroupComp.SetExpectedLiftAction(controllerGroupId, action, lowerStartCell);
        }
        else
        {
            wantedLiftAction = action;
            if (action == ULS_LiftActionRequest.Lower)
            {
                liftActionStartCell = lowerStartCell;
            }
        }

        UpdateLiftDesignation();
    }


    public void CancelLiftAction()
    {
        if (HasGroupIntentSource)
        {
            GroupComp.SetExpectedLiftAction(controllerGroupId, ULS_LiftActionRequest.None, IntVec3.Invalid);
        }

        wantedLiftAction = ULS_LiftActionRequest.None;
        liftActionStartCell = IntVec3.Invalid;
        UpdateLiftDesignation();
        RefreshGizmoCache();
    }


    // 只给加载期迁移：把旧档写在成员上的意图折进组字典后清空
    internal ULS_LiftActionRequest LegacyWantedLiftAction => wantedLiftAction;

    internal IntVec3 LegacyLiftActionStartCell => liftActionStartCell;

    internal void ClearLegacyLiftIntentFields()
    {
        wantedLiftAction = ULS_LiftActionRequest.None;
        liftActionStartCell = IntVec3.Invalid;
    }


    private int controllerGroupId;

    // 纯内存属性（不序列化），由 ULS_MultiCellGroupMapComponent 加载期统一单向派发
    internal IntVec3 MultiCellGroupRootCell { get; set; } = IntVec3.Invalid;

    internal int ControllerGroupId
    {
        get => controllerGroupId;
        set
        {
            controllerGroupId = value;
            InvalidateGizmoCache();
        }
    }

    internal Thing StoredThing
    {
        get
        {
            if (innerContainer == null || innerContainer.Count == 0)
            {
                return null;
            }

            return innerContainer[0];
        }
    }

    public bool HasStored
    {
        get
        {
            ThingOwner<Thing> container = innerContainer;
            if (container != null)
            {
                return container.Count > 0;
            }

            return false;
        }
    }

    internal float StoredThingMarketValueIgnoreHp => storedThingMarketValueIgnoreHp;


    public override string GetInspectString()
    {
        StringBuilder sb = new StringBuilder();
        string baseText = base.GetInspectString();
        if (!baseText.NullOrEmpty())
        {
            sb.Append(baseText);
        }

        if (controllerGroupId >= 1)
        {
            AppendInspectLine(sb, "ULS_Inspect_GroupId".Translate(controllerGroupId));
        }

        Thing stored = StoredThing;
        if (stored != null)
        {
            AppendInspectLine(sb, "ULS_Inspect_Stored".Translate(stored.LabelCap));
        }

        if (TryGetLiftProgress01(out float progress01, out bool isRaising))
        {
            string key = isRaising ? "ULS_Inspect_Raising" : "ULS_Inspect_Lowering";
            AppendInspectLine(sb, key.Translate(progress01.ToStringPercent()));
        }

        return sb.ToString();
    }


    protected override void ReceiveCompSignal(string signal)
    {
        base.ReceiveCompSignal(signal);
        if (signal == CompPowerTrader.PowerTurnedOnSignal ||
            signal == CompPowerTrader.PowerTurnedOffSignal)
        {
            InvalidateGroupGizmoCaches();
        }
    }


    private static void AppendInspectLine(StringBuilder sb, TaggedString line)
    {
        if (sb.Length > 0)
        {
            sb.AppendLine();
        }

        sb.Append(line);
    }


    public override void PostMake()
    {
        base.PostMake();
        innerContainer ??= new ThingOwner<Thing>(this, oneStackOnly: true);
    }


    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);

        if (map != null)
        {
            cachedLiftRequestComp = map.GetComponent<ULS_LiftRequestMapComponent>();
            cachedGroupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        }

        RefreshPowerCacheAndOutput();

        if (map != null)
        {
            ULS_ControllerGroupMapComponent groupComp = cachedGroupComp;
            if (groupComp != null)
            {
                if (respawningAfterLoad)
                {
                    if (controllerGroupId < 1)
                    {
                        controllerGroupId = groupComp.CreateNewGroupId();
                    }
                }
                else
                {
                    if (controllerGroupId < 1)
                    {
                        bool isAutoController = ULS_AutoGroupUtility.IsAutoController(this);
                        int minNeighborGroupId = int.MaxValue;

                        foreach (var t in GenAdj.CardinalDirections)
                        {
                            IntVec3 neighborCell = Position + t;
                            if (neighborCell.InBounds(map) &&
                                ULS_Utility.TryGetControllerAt(map, neighborCell,
                                    out Building_WallController neighborController))
                            {
                                bool neighborIsAuto = ULS_AutoGroupUtility.IsAutoController(neighborController);
                                if (neighborIsAuto != isAutoController)
                                {
                                    continue;
                                }

                                int neighborGroupId = neighborController.ControllerGroupId;
                                if (neighborGroupId > 0 &&
                                    (ULS_AutoGroupUtility.IsGroupCompatibleForAutoMerge(map, neighborGroupId,
                                        isAutoController)) &&
                                    neighborGroupId < minNeighborGroupId)
                                {
                                    minNeighborGroupId = neighborGroupId;
                                }
                            }
                        }

                        controllerGroupId = (minNeighborGroupId != int.MaxValue)
                            ? minNeighborGroupId
                            : groupComp.CreateNewGroupId();
                    }
                }

                groupComp.RegisterOrUpdateController(this);

                if (ULS_AutoGroupUtility.IsAutoController(this))
                {
                    map.GetComponent<ULS_AutoGroupMapComponent>()?.NotifyAutoGroupsDirty();
                }

                if (!respawningAfterLoad)
                {
                    map.GetComponent<ULS_MultiCellGroupMapComponent>()?.TryRejoinController(this);
                }
            }
        }

        if (respawningAfterLoad && InLiftProcess)
        {
            EnsureLiftBlocker();
            ApplyActivePowerInternal(active: true);
            cachedGroupComp?.RegisterAnimatingController(this);
            StartLiftSound(playStart: false);
        }

        // 反直觉：加载期只 InvalidateGizmoCache；意图对账推迟到 FinalizeInit
        if (respawningAfterLoad)
        {
            InvalidateGizmoCache();
        }
        else
        {
            RefreshGizmoCache();
        }
    }

    public override void PreSwapMap()
    {
        base.PreSwapMap();

        if (InLiftProcess && cachedGroupComp != null)
        {
            StopLiftSound(playStop: false);
            cachedGroupComp.DeregisterAnimatingController(this);
        }

        preSwapPosition = Position;
    }

    public override void PostSwapMap()
    {
        base.PostSwapMap();

        // 纯内存字段：PostSwapMap 时清空，等待 TryRebuildMultiCellGroupAfterTransfer 重新派发
        MultiCellGroupRootCell = IntVec3.Invalid;

        if (HasStored && preSwapPosition.IsValid)
        {
            // 反直觉：控制器自身 Rotation 反映不出飞船旋转，增量只能取飞船着陆时的 Rotation
            int deltaRotInt = Find.CurrentGravship?.Rotation.AsInt ?? 0;
            Rot4 deltaRot = new Rot4(deltaRotInt);
            bool hasRotation = deltaRotInt != 0;

            if (storedCell.IsValid)
            {
                IntVec3 oldOffset = storedCell - preSwapPosition;
                storedCell = Position + (hasRotation ? oldOffset.RotatedBy(deltaRot) : oldOffset);
            }

            if (hasRotation)
            {
                storedRotation = new Rot4((storedRotation.AsInt + deltaRotInt) % 4);
            }

            if (storedLinkMaskCells is { Count: > 0 })
            {
                for (int i = 0; i < storedLinkMaskCells.Count; i++)
                {
                    IntVec3 cellOffset = storedLinkMaskCells[i] - preSwapPosition;
                    storedLinkMaskCells[i] = Position + (hasRotation ? cellOffset.RotatedBy(deltaRot) : cellOffset);

                    if (hasRotation && storedLinkMaskValues != null && i < storedLinkMaskValues.Count)
                    {
                        int mask = storedLinkMaskValues[i];
                        mask = ((mask << deltaRotInt) | (mask >> (4 - deltaRotInt))) & 0xF;
                        storedLinkMaskValues[i] = (byte)mask;
                    }
                }
            }
        }

        if (InLiftProcess && liftBlockerCell.IsValid && preSwapPosition.IsValid)
        {
            int deltaRotInt = Find.CurrentGravship?.Rotation.AsInt ?? 0;
            Rot4 deltaRot = new Rot4(deltaRotInt);
            bool hasRotation = deltaRotInt != 0;

            IntVec3 oldOffset = liftBlockerCell - preSwapPosition;
            liftBlockerCell = Position + (hasRotation ? oldOffset.RotatedBy(deltaRot) : oldOffset);
        }

        if (InLiftProcess && cachedGroupComp != null)
        {
            EnsureLiftBlocker();
            ApplyActivePowerInternal(active: true);
            cachedGroupComp.RegisterAnimatingController(this);
            StartLiftSound(playStart: false);
        }

        if (HasStored)
        {
            // 必须推迟到新地图首次 Tick：此刻组员格尚未全部落位
            var multiCellComp = Map?.GetComponent<ULS_MultiCellGroupMapComponent>();
            if (multiCellComp != null)
            {
                multiCellComp.RegisterPendingRebuild(this);
            }
        }
    }

    internal void TryRebuildMultiCellGroupAfterTransfer()
    {
        Map map = Map;
        Thing stored = StoredThing;
        if (map == null || stored == null || stored.def == null || stored.def.size == IntVec2.One)
            return;

        ULS_MultiCellGroupMapComponent multiCellComp =
            map.GetComponent<ULS_MultiCellGroupMapComponent>();
        if (multiCellComp == null) return;

        if (multiCellComp.HasGroup(Position)) return;

        CellRect footprint = GenAdj.OccupiedRect(Position, storedRotation, stored.def.size);

        List<IntVec3> memberCells = new List<IntVec3>();
        List<Building_WallController> memberControllers = new List<Building_WallController>();

        foreach (IntVec3 cell in footprint)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out var controller))
            {
                return;
            }

            // ULS_MultiCellGroupRecord 设计上 memberCells 不含主控格
            if (cell != Position)
            {
                memberCells.Add(cell);
            }
            memberControllers.Add(controller);
        }

        multiCellComp.TryAddGroup(new ULS_MultiCellGroupRecord(Position, Position, memberCells));

        // 必须主动标脏，否则成员格保持旧贴图
        foreach (var c in memberControllers)
        {
            c.MultiCellGroupRootCell = Position;
            map.mapDrawer.MapMeshDirty(c.Position, MapMeshFlagDefOf.Things);
            map.mapDrawer.MapMeshDirty(c.Position, MapMeshFlagDefOf.Buildings);
        }
    }
    public override void ExposeData()
    {
        base.ExposeData();

        Scribe_Deep.Look(ref innerContainer, "innerContainer", this);
        Scribe_Values.Look(ref storedRotation, "storedRotation", Rot4.North);
        Scribe_Values.Look(ref storedCell, "storedCell", IntVec3.Invalid);
        Scribe_Values.Look(ref controllerGroupId, "controllerGroupId");
        Scribe_Values.Look(ref storedThingMarketValueIgnoreHp, "storedThingMarketValueIgnoreHp");

        Scribe_Collections.Look(ref storedLinkMaskCells, "storedLinkMaskCells", LookMode.Value);
        Scribe_Collections.Look(ref storedLinkMaskValues, "storedLinkMaskValues", LookMode.Value);

        Scribe_Values.Look(ref liftProcessState, "liftProcessState");
        Scribe_Values.Look(ref liftTicksRemaining, "liftTicksRemaining");
        Scribe_Values.Look(ref liftTicksTotal, "liftTicksTotal");
        Scribe_Values.Look(ref liftBlockerCell, "liftBlockerCell", IntVec3.Invalid);
        Scribe_Values.Look(ref liftFinalizeOnComplete, "liftFinalizeOnComplete", defaultValue: false);

        Scribe_Values.Look(ref liftActionStartCell, "liftActionStartCell", IntVec3.Invalid);
        Scribe_Values.Look(ref wantedLiftAction, "wantedLiftAction");

        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            bool pending = false;
            bool isRaise = false;
            Scribe_Values.Look(ref pending, "liftActionPending", false);
            Scribe_Values.Look(ref isRaise, "liftActionIsRaise", false);
            if (wantedLiftAction == ULS_LiftActionRequest.None && pending)
            {
                wantedLiftAction = isRaise
                    ? ULS_LiftActionRequest.Raise
                    : ULS_LiftActionRequest.Lower;
            }
        }

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            innerContainer ??= new ThingOwner<Thing>(this, oneStackOnly: true);

            if (!HasStored)
            {
                storedThingMarketValueIgnoreHp = 0f;
            }
            else if (StoredThing is Building building &&
                     building.Faction == Faction.OfPlayer &&
                     storedThingMarketValueIgnoreHp <= 0f)
            {
                storedThingMarketValueIgnoreHp = building.GetStatValue(StatDefOf.MarketValueIgnoreHp);
            }

            storedLinkMaskCells ??= new List<IntVec3>();
            storedLinkMaskValues ??= new List<byte>();

            if (storedLinkMaskCells.Count != storedLinkMaskValues.Count)
            {
                storedLinkMaskCells.Clear();
                storedLinkMaskValues.Clear();
            }
        }
    }

    internal bool TryGetStoredLinkDirections(IntVec3 cell, out LinkDirections linkDirections)
    {
        linkDirections = LinkDirections.None;

        if (storedLinkMaskCells == null || storedLinkMaskValues == null)
        {
            return false;
        }

        for (int i = 0; i < storedLinkMaskCells.Count; i++)
        {
            if (storedLinkMaskCells[i] == cell)
            {
                linkDirections = (LinkDirections)storedLinkMaskValues[i];
                return true;
            }
        }

        return false;
    }
    private void ClearStoredLinkMaskCache()
    {
        storedLinkMaskCells?.Clear();
        storedLinkMaskValues?.Clear();
    }

    // 降下前缓存 Linked 连接；比特掩码 bit0=北 bit1=东 bit2=南 bit3=西
    private void CacheStoredLinkMaskForBuilding(Building building, Map map)
    {
        if (building == null || map == null)
        {
            return;
        }

        storedLinkMaskCells ??= new List<IntVec3>();
        storedLinkMaskValues ??= new List<byte>();

        storedLinkMaskCells.Clear();
        storedLinkMaskValues.Clear();

        if (building.def?.graphicData == null)
        {
            return;
        }

        if (building.Graphic is not Graphic_Linked)
        {
            return;
        }

        LinkFlags linkFlags = building.def.graphicData.linkFlags;
        if (linkFlags == LinkFlags.None)
        {
            return;
        }

        IntVec3 parentPos = building.Position;

        foreach (IntVec3 cell in building.OccupiedRect())
        {
            int mask = 0;
            int bit = 1;

            for (int i = 0; i < 4; i++)
            {
                IntVec3 neighbor = cell + GenAdj.CardinalDirections[i];

                if (!neighbor.InBounds(map))
                {
                    if ((linkFlags & LinkFlags.MapEdge) != 0)
                    {
                        mask += bit;
                    }
                }
                else
                {
                    // 镜像 vanilla：子结构不一致则不连接，空分支有意为之，勿删
                    if (ModsConfig.OdysseyActive &&
                        ((map.terrainGrid.FoundationAt(neighbor)?.IsSubstructure ?? false) !=
                         (map.terrainGrid.FoundationAt(parentPos)?.IsSubstructure ?? false)))
                    {
                    }
                    else if ((map.linkGrid.LinkFlagsAt(neighbor) & linkFlags) != 0)
                    {
                        mask += bit;
                    }
                }

                bit *= 2;
            }

            storedLinkMaskCells.Add(cell);
            storedLinkMaskValues.Add((byte)mask);
        }
    }


    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        Map map = Map;
        int groupId = controllerGroupId;
        ULS_ControllerGroupMapComponent groupComp = cachedGroupComp;

        // 飞船带走（WillReplace）不得改组预期、不得迁指定：实例会在新图 SpawnSetup 重新登记
        bool leavingForGood = mode != DestroyMode.WillReplace;
        if (leavingForGood && map != null)
        {
            map.designationManager.DesignationOn(this, ULS_DesignationDefOf.ULS_FlickLiftStructure)?.Delete();
            groupComp?.SyncGroupIntentDesignation(groupId, LiftActionPending, excluded: this);
        }

        groupComp?.DeregisterController(this);

        // 同组尚有成员：队列改指向新代表
        bool groupStillOnMap = groupComp != null && groupComp.TryGetGroupControllerCells(groupId, out _);
        if (groupStillOnMap)
        {
            cachedLiftRequestComp?.RepointGroupRequests(groupId, groupComp.GetIntentRepresentative(groupId));
        }
        else
        {
            cachedLiftRequestComp?.RemoveRequestsForGroup(groupId);
            if (leavingForGood)
            {
                groupComp?.DiscardGroupIntent(groupId);
            }
        }

        if (map != null && ULS_AutoGroupUtility.IsAutoController(this))
        {
            map.GetComponent<ULS_AutoGroupMapComponent>()?.NotifyAutoGroupsDirty();
        }

        base.DeSpawn(mode);
    }


    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        ClearLiftProcessAndRemoveBlocker();

        // 必须在 base.Destroy 前记录，调用后无法访问 Map
        Map map = Map;

        if (map != null && MultiCellGroupRootCell.IsValid)
        {
            ULS_MultiCellGroupMapComponent multiCellComp = map.GetComponent<ULS_MultiCellGroupMapComponent>();
            if (multiCellComp != null)
            {
                bool isRealDestroy = mode is DestroyMode.KillFinalize
                    or DestroyMode.Deconstruct
                    or DestroyMode.FailConstruction;
                if (isRealDestroy)
                {
                    ApplyStoredSupportLoss(map);
                }
                else
                {
                    multiCellComp.RemoveDestroyedMemberCell(this);
                }

                base.Destroy(mode);
                return;
            }
        }

        DestroyStored(map);
        base.Destroy(mode);
    }


    public ThingOwner GetDirectlyHeldThings()
    {
        return innerContainer;
    }


    public void GetChildHolders(List<IThingHolder> outChildren)
    {
        if (innerContainer is not null)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, innerContainer);
        }
    }

    public ushort PathFindCostFor(Pawn pawn)
    {
        return ULS_AutoGroupPathing.PathFindCostFor(this, pawn);
    }

    public CellRect GetOccupiedRect()
    {
        return this.OccupiedRect();
    }
}