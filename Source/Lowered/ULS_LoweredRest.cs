using Verse.AI;

namespace Universal_Lift_Structure;

internal static class ULS_LoweredRest
{
    private const float ChargePerTick = Building_MechCharger.ChargePerDay / GenDate.TicksPerDay;

    private const int DisturbanceTicks = 400;

    private const int NeedUpdateInterval = 150;

    private static readonly AccessTools.FieldRef<Building_MechCharger, float> WasteProducedField =
        AccessTools.FieldRefAccess<Building_MechCharger, float>("wasteProduced");

    [ULS_ScratchBuffer]
    private static Pawn scopedPawn;

    [ULS_ScratchBuffer]
    private static Building_Bed scopedBed;

    internal readonly ref struct BedScope
    {
        private readonly Pawn wasPawn;
        private readonly Building_Bed wasBed;

        internal BedScope(Pawn pawn, ULS_LoweredRecord record)
        {
            wasPawn = scopedPawn;
            wasBed = scopedBed;
            scopedPawn = pawn;
            scopedBed = record == null ? null : UsableBed(record);
        }

        public void Dispose()
        {
            scopedPawn = wasPawn;
            scopedBed = wasBed;
        }
    }

    internal static bool TryScopedBed(Pawn pawn, out Building_Bed bed)
    {
        bed = scopedBed;
        return bed != null && ReferenceEquals(scopedPawn, pawn);
    }

    internal static ULS_LoweredRecord RecordOf(Pawn pawn)
    {
        return (pawn.ParentHolder as Thing_ULS_ControllerContainer)?.RecordOf(pawn);
    }

    internal static Building_Bed UsableBed(ULS_LoweredRecord record)
    {
        return record.bed is { Destroyed: false } bed &&
               (bed.ParentHolder is Thing_ULS_ControllerContainer ||
                bed.Spawned && bed.OccupiedRect().Contains(ULS_LoweredPlacement.Anchor(record)))
            ? bed
            : null;
    }

    internal static void Capture(ULS_LoweredRecord record, Pawn pawn)
    {
        if (pawn.jobs?.curDriver is not { } driver)
        {
            return;
        }

        record.bed = pawn.CurrentBed();
        record.asleep = driver.asleep;
        record.awakeRestJob = pawn.CurJobDef != JobDefOf.LayDown && pawn.CurJobDef != JobDefOf.Deathrest;
        record.selfShutdown = pawn.CurJobDef == JobDefOf.SelfShutdown;
        record.mechCharger = pawn.needs?.energy?.currentCharger;
        if (pawn.jobs.posture.Laying() && (!pawn.Downed || record.bed != null || record.asleep))
        {
            record.restPosture = pawn.jobs.posture;
        }
    }

    internal static void Tick(Pawn pawn)
    {
        ULS_LoweredRecord record = RecordOf(pawn);
        if (record == null || pawn.Dead)
        {
            pawn.DoTick();
            return;
        }

        Building_Bed bed = UsableBed(record);
        Need_MechEnergy energy = pawn.needs?.energy;
        bool lowEnergyShutdown = energy is { IsLowEnergySelfShutdown: true };
        SyncPosture(pawn, record, bed);
        if (record.asleep && pawn.needs?.rest is { } rest)
        {
            rest.TickResting(RestEffectiveness(bed));
        }

        if (energy != null && ChargingAt(pawn, record) is { } charger)
        {
            Charge(pawn, energy, charger);
        }

        using (new BedScope(pawn, record))
        {
            pawn.DoTick();
        }

        if (energy == null || pawn.Dead)
        {
            return;
        }

        if (energy.CurLevel <= 0f)
        {
            record.selfShutdown = true;
        }
        else if (lowEnergyShutdown && !energy.IsLowEnergySelfShutdown)
        {
            record.selfShutdown = false;
            record.asleep = false;
        }
    }

    private static void SyncPosture(Pawn pawn, ULS_LoweredRecord record, Building_Bed bed)
    {
        if (pawn.jobs?.curDriver is not { } driver)
        {
            return;
        }

        PawnPosture posture = RestPosture(record, bed);
        record.asleep = posture.Laying() && !pawn.InMentalState && (record.asleep
            ? record.selfShutdown || !RestUtility.ShouldWakeUp(pawn) && !Disturbed(pawn)
            : !record.awakeRestJob && FallsAsleep(pawn));
        driver.asleep = record.asleep;
        pawn.jobs.posture = posture;
    }

    private static PawnPosture RestPosture(ULS_LoweredRecord record, Building_Bed bed)
    {
        if (bed != null)
        {
            return record.restPosture.InBed() ? record.restPosture : PawnPosture.LayingInBed;
        }

        if (record.restPosture.Laying() && !record.restPosture.InBed())
        {
            return record.restPosture;
        }

        return record.asleep ? PawnPosture.LayingOnGroundNormal : PawnPosture.Standing;
    }

    private static bool Disturbed(Pawn pawn)
    {
        return pawn.mindState != null &&
               Find.TickManager.TicksGame - pawn.mindState.lastDisturbanceTick < DisturbanceTicks;
    }

    private static bool FallsAsleep(Pawn pawn)
    {
        if (pawn.needs?.rest == null || !RestUtility.CanFallAsleep(pawn))
        {
            return false;
        }

        LifeStageDef stage = pawn.ageTracker.CurLifeStage;
        return stage.canVoluntarilySleep || stage.involuntarySleepMTBDaysFromRest is { } curve &&
            pawn.IsHashIntervalTick(NeedUpdateInterval) &&
            Rand.MTBEventOccurs(curve.Evaluate(pawn.needs.rest.CurLevelPercentage), GenDate.TicksPerDay,
                NeedUpdateInterval);
    }

    private static float RestEffectiveness(Building_Bed bed)
    {
        StatDef stat = StatDefOf.BedRestEffectiveness;
        return bed != null && bed.def.statBases.StatListContains(stat)
            ? bed.GetStatValue(stat, applyPostProcess: true, cacheStaleAfterTicks: 15)
            : stat.valueIfMissing;
    }

    internal static Building_MechCharger ChargingAt(Pawn pawn, ULS_LoweredRecord record)
    {
        return record.mechCharger is { Destroyed: false, IsFullOfWaste: false } charger &&
               charger.ParentHolder is Thing_ULS_ControllerContainer && Supplied(charger) &&
               pawn.needs.energy.CurLevel < JobGiver_GetEnergy.GetMaxRechargeLimit(pawn)
            ? charger
            : null;
    }

    internal static bool Supplied(ThingWithComps structure)
    {
        return FlickUtility.WantsToBeOn(structure) && !structure.IsBrokenDown() &&
               ULS_LoweredSubtree.ControllerFor(structure) is Building_LiftController { LiftPowerAvailable: true };
    }

    private static void Charge(Pawn pawn, Need_MechEnergy energy, Building_MechCharger charger)
    {
        energy.CurLevel += ChargePerTick;
        int cycle = charger.Container.Props.stackLimit;
        ref float waste = ref WasteProducedField(charger);
        waste = Math.Clamp(waste + pawn.GetStatValue(StatDefOf.WastepacksPerRecharge) * (ChargePerTick / energy.MaxLevel),
            0f, cycle);
        if (waste >= cycle && !charger.Container.innerContainer.Any)
        {
            waste = 0f;
            charger.GetComp<CompWasteProducer>().ProduceWaste(cycle);
        }
    }
}
