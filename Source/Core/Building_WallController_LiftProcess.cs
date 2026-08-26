using Verse.Sound;

namespace Universal_Lift_Structure;

public partial class Building_WallController
{
    internal enum LiftProcessState
    {
        None,
        Raising,
        Lowering
    }


    private LiftProcessState liftProcessState;
    private int liftTicksRemaining;
    private int liftTicksTotal;
    private IntVec3 liftBlockerCell = IntVec3.Invalid;
    private bool liftFinalizeOnComplete; // 仅主控者在完成后执行实际生成逻辑
    private Sustainer liftSustainer;
    private bool pathGridHalfOpenPassable;

    private const int LiftFleckIntervalTicks = 20;
    private const float LiftFleckRadius = 0.7f;
    private const float LiftFleckScale = 1f;
    private const int LiftBurstCount = 6;
    private const float LiftBurstRadius = 1.3f;
    private const float LiftBurstScale = 1.3f;


    internal bool InLiftProcess
    {
        get
        {
            if (liftProcessState != LiftProcessState.None)
            {
                return liftTicksRemaining > 0;
            }

            return false;
        }
    }


    internal bool InLiftProcessForUI => InLiftProcess;

    internal bool IsRaisingProcess => liftProcessState == LiftProcessState.Raising;

    internal bool DoorModeBlockedByPower => PowerFeatureEnabled && HasPowerComp && !PowerOn;

    internal float GetOpenness01()
    {
        if (!InLiftProcess)
        {
            return HasStored ? 1f : 0f;
        }

        if (!TryGetLiftProgress01(out float progress01, out bool isRaising))
        {
            return HasStored ? 1f : 0f;
        }

        return isRaising ? 1f - progress01 : progress01;
    }

    internal bool IsHalfOpenPassable()
    {
        return InLiftProcess && GetOpenness01() >= ULS_AutoGroupPathing.PassThroughThreshold01;
    }

    internal int TicksUntilHalfOpenPassable()
    {
        if (!InLiftProcess || liftTicksTotal <= 0)
        {
            return 0;
        }

        int thresholdRemaining = Mathf.CeilToInt(ULS_AutoGroupPathing.PassThroughThreshold01 * liftTicksTotal);
        return Mathf.Max(0, liftTicksRemaining - thresholdRemaining);
    }

    internal int EstimateLiftTicksForCurrentEdifice()
    {
        Map map = Map;
        if (map == null)
        {
            return 60;
        }

        Building edifice = map.edificeGrid[Position];
        if (edifice == null || edifice.def == ULS_ThingDefOf.ULS_LiftBlocker)
        {
            return HasStored ? CalculateLiftTicks(StoredThing) : 60;
        }

        return CalculateLiftTicks(edifice);
    }


    internal bool TryGetLiftProgress01(out float progress01, out bool isRaising)
    {
        if (!InLiftProcess || liftTicksTotal <= 0)
        {
            progress01 = 0f;
            isRaising = false;
            return false;
        }

        isRaising = liftProcessState == LiftProcessState.Raising;
        float totalTicks = liftTicksTotal;
        float remainingTicks = liftTicksRemaining;

        if (isRaising)
        {
            progress01 = 1f - remainingTicks / totalTicks;
        }
        else if (liftProcessState == LiftProcessState.Lowering)
        {
            progress01 = 1f - remainingTicks / totalTicks;
        }
        else
        {
            progress01 = 0f;
            return false;
        }

        progress01 = Mathf.Clamp01(progress01);
        return true;
    }


    internal bool TryGetActiveLiftBlockerCell(out IntVec3 cell)
    {
        if (InLiftProcess && liftBlockerCell.IsValid)
        {
            cell = liftBlockerCell;
            return true;
        }

        cell = IntVec3.Invalid;
        return false;
    }


    internal static int CalculateLiftTicks(Thing thing)
    {
        if (thing == null)
        {
            return 60;
        }

        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        float hpMultiplier = settings?.liftDurationHpSet ?? 1f;
        float massMultiplier = settings?.liftDurationMassSet ?? 1f;

        float hpTicks = thing.MaxHitPoints * 0.1f * hpMultiplier;
        float massTicks = thing.GetStatValue(StatDefOf.Mass) * massMultiplier;
        int calculatedTicks = Mathf.RoundToInt(hpTicks + massTicks);

        return Mathf.Clamp(calculatedTicks, 60, 2000);
    }


    private void ThrowLiftDustFleck(bool burst)
    {
        Map map = Map;
        if (map == null || !Spawned)
        {
            return;
        }

        Vector3 basePos = Position.ToVector3Shifted();
        float altitude = AltitudeLayer.MoteLow.AltitudeFor();

        int count = burst ? LiftBurstCount : 1;
        float radius = burst ? LiftBurstRadius : LiftFleckRadius;
        float scale = burst ? LiftBurstScale : LiftFleckScale;

        for (int i = 0; i < count; i++)
        {
            Vector3 drawPos = (basePos + Gen.RandomHorizontalVector(radius)).WithY(altitude);
            FleckMaker.ThrowDustPuff(drawPos, map, scale);
        }
    }


    private void BeginLiftProcess(LiftProcessState state, IntVec3 blockerCell, int ticksTotal, bool finalizeOnComplete)
    {
        if (ticksTotal < 1)
        {
            ticksTotal = 1;
        }

        liftProcessState = state;
        liftTicksTotal = ticksTotal;
        liftTicksRemaining = ticksTotal;
        pathGridHalfOpenPassable = false;
        liftBlockerCell = blockerCell;
        liftFinalizeOnComplete = finalizeOnComplete;

        ApplyActivePowerInternal(active: true);
        cachedGroupComp?.RegisterAnimatingController(this);
        EnsureLiftBlocker();
        ThrowLiftDustFleck(burst: true);
        StartLiftSound(playStart: true);
        InvalidateGroupGizmoCaches();
        ULS_AutoGroupPathing.DirtyPathingAt(Map, Position);

        // 桥版控制器：raise 开始时必须先铺桥，不能等升起完成
        if (state == LiftProcessState.Raising)
        {
            this.TryGetComp<Comp_ULS_Bridge>()?.OnRaiseStarted(this);
        }
    }


    internal void ClearLiftProcessAndRemoveBlocker()
    {
        bool playStop = InLiftProcess;
        StopLiftSound(playStop);
        DestroyLiftBlockerIfAny();

        liftProcessState = LiftProcessState.None;
        liftTicksRemaining = 0;
        liftTicksTotal = 0;
        liftBlockerCell = IntVec3.Invalid;
        liftFinalizeOnComplete = false;
        pathGridHalfOpenPassable = false;

        cachedGroupComp?.DeregisterAnimatingController(this);
        ApplyActivePowerInternal(active: false);
        InvalidateGroupGizmoCaches();
        cachedGroupComp?.NotifyLiftPhysicalChanged(controllerGroupId);

        Map map = Map;
        if (map != null)
        {
            map.mapDrawer.MapMeshDirty(Position, MapMeshFlagDefOf.Things);
            map.mapDrawer.MapMeshDirty(Position, MapMeshFlagDefOf.Buildings);
            ULS_AutoGroupPathing.DirtyPathingAt(map, Position);
        }
    }


    // 非正常结束才走这里。升起完成时 HasStored 仍真，若在 Clear 里 Sync 会提前撤桥
    internal void AbortLiftProcess()
    {
        ClearLiftProcessAndRemoveBlocker();
        this.TryGetComp<Comp_ULS_Bridge>()?.SyncToStoredState();
        cachedGroupComp?.NotifyLiftPhysicalChanged(controllerGroupId);
    }


    private void TryStartLoweringProcess(IntVec3 blockerCell, int ticks)
    {
        if (InLiftProcess)
        {
            return;
        }

        BeginLiftProcess(LiftProcessState.Lowering, blockerCell, ticks, finalizeOnComplete: false);
    }


    private bool TryStartRaisingProcess(Map map)
    {
        if (map == null || InLiftProcess || !HasStored)
        {
            return false;
        }

        Thing storedThing = StoredThing;
        if (storedThing == null)
        {
            storedCell = IntVec3.Invalid;
            storedThingMarketValueIgnoreHp = 0f;
            return false;
        }

        IntVec3 spawnCell = storedCell.IsValid ? storedCell : Position;
        if (!IsStoredFootprintFullySupported(map) || IsBlockedForRaise(map, spawnCell, storedThing))
        {
            return false;
        }

        int ticksTotal = CalculateLiftTicks(storedThing);

        using var _ = new PooledHashSet<Building_WallController>(out var memberControllers);
        GetMultiCellMemberControllersOrSelf(map, memberControllers);

        foreach (Building_WallController member in memberControllers)
        {
            if (member == null || member.InLiftProcess)
            {
                return false;
            }
        }

        foreach (Building_WallController member in memberControllers)
        {
            bool finalizeOnComplete = (member == this);
            member.BeginLiftProcess(LiftProcessState.Raising, member.Position, ticksTotal, finalizeOnComplete);
        }

        return true;
    }


    private void EnsureLiftBlocker()
    {
        Map map = Map;
        if (map != null && liftBlockerCell.IsValid && liftBlockerCell.InBounds(map))
        {
            Building existing = map.edificeGrid[liftBlockerCell];
            if (existing != null && existing.def == ULS_ThingDefOf.ULS_LiftBlocker)
            {
                return;
            }

            GenSpawn.Spawn(ThingMaker.MakeThing(ULS_ThingDefOf.ULS_LiftBlocker), liftBlockerCell, map,
                WipeMode.VanishOrMoveAside);
        }
    }


    private void DestroyLiftBlockerIfAny()
    {
        Map map = Map;
        if (map != null && liftBlockerCell.IsValid && liftBlockerCell.InBounds(map))
        {
            Building blocker = map.edificeGrid[liftBlockerCell];
            if (blocker != null && blocker.def == ULS_ThingDefOf.ULS_LiftBlocker && !blocker.Destroyed)
            {
                blocker.Destroy();
            }
        }
    }


    // 由 ULS_ControllerGroupMapComponent.MapComponentTick 调用
    internal void TickLiftProcess()
    {
        if (!InLiftProcess)
        {
            return;
        }

        MaintainLiftSound();

        if (PowerFeatureEnabled)
        {
            if (!PowerOn)
            {
                HandlePowerLossDuringLift();
                return;
            }

            ApplyActivePowerInternal(active: true);
        }

        if (liftTicksRemaining % 60 == 0)
        {
            EnsureLiftBlocker();
        }

        int elapsed = liftTicksTotal - liftTicksRemaining;
        if (elapsed > 0 && elapsed % LiftFleckIntervalTicks == 0)
        {
            ThrowLiftDustFleck(burst: false);
        }

        liftTicksRemaining--;

        bool halfOpenNow = IsHalfOpenPassable();
        if (halfOpenNow != pathGridHalfOpenPassable)
        {
            pathGridHalfOpenPassable = halfOpenNow;
            ULS_AutoGroupPathing.DirtyPathingAt(Map, Position);
        }

        if (liftProcessState == LiftProcessState.Raising &&
            ULS_AutoGroupPathing.CellOccupiedLikeDoor(Map, liftBlockerCell.IsValid ? liftBlockerCell : Position))
        {
            AbortLiftProcess();
            Map.GetComponent<ULS_AutoGroupMapComponent>()?.NotifyRaiseAbortedByOccupancy(controllerGroupId);
            return;
        }

        if (liftTicksRemaining > 0)
        {
            return;
        }

        ThrowLiftDustFleck(burst: true);

        LiftProcessState completedState = liftProcessState;
        bool shouldFinalize = liftFinalizeOnComplete;

        ClearLiftProcessAndRemoveBlocker();

        // 桥版：lower 完成时每个 member 都须撤桥，不受 shouldFinalize 限制
        if (completedState == LiftProcessState.Lowering)
        {
            this.TryGetComp<Comp_ULS_Bridge>()?.OnLowerCompleted(this);
        }

        if (completedState == LiftProcessState.Raising && shouldFinalize)
        {
            Map map = Map;
            if (map == null || !HasStored)
            {
                return;
            }

            Thing storedThing = StoredThing;
            if (storedThing == null)
            {
                storedCell = IntVec3.Invalid;
                storedThingMarketValueIgnoreHp = 0f;
                return;
            }

            IntVec3 spawnCell = storedCell.IsValid ? storedCell : Position;

            if (!IsBlockedForRaise(map, spawnCell, storedThing))
            {
                TryRaiseNoMessage(map);
            }
            else
            {
                Log.Warning("[ULS] 预期外行为: 升降控制器升起结构时在其上建造了结构");
            }
        }
    }


    // 反直觉：重叠播放不会让旧声部 Ended，必须显式 Stop
    internal void StartLiftSound(bool playStart)
    {
        StopLiftSound(playStop: false);
        if (UniversalLiftStructureMod.Settings is { muteLiftSound: true })
        {
            return;
        }

        if (playStart)
        {
            ULS_SoundDefOf.ULS_Lift_StartStop.PlayOneShot(SoundInfo.InMap(this));
        }

        liftSustainer = ULS_SoundDefOf.ULS_Lift_Ambience.TrySpawnSustainer(
            SoundInfo.InMap(this, MaintenanceType.PerTick));
    }


    internal void StopLiftSound(bool playStop)
    {
        if (liftSustainer is { Ended: false })
        {
            liftSustainer.End();
        }

        liftSustainer = null;
        if (playStop && Spawned && UniversalLiftStructureMod.Settings is not { muteLiftSound: true })
        {
            ULS_SoundDefOf.ULS_Lift_StartStop.PlayOneShot(SoundInfo.InMap(this));
        }
    }


    private void MaintainLiftSound()
    {
        if (UniversalLiftStructureMod.Settings is { muteLiftSound: true })
        {
            StopLiftSound(playStop: false);
            return;
        }

        if (liftSustainer == null || liftSustainer.Ended)
        {
            liftSustainer = ULS_SoundDefOf.ULS_Lift_Ambience.TrySpawnSustainer(
                SoundInfo.InMap(this, MaintenanceType.PerTick));
            return;
        }

        liftSustainer.Maintain();
    }
}
