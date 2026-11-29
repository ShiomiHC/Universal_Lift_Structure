namespace Universal_Lift_Structure;

internal static class ULS_LoweredElapsed
{
    private static readonly AccessTools.FieldRef<Filth, int> FilthGrowTickField =
        AccessTools.FieldRefAccess<Filth, int>("growTick");

    private static readonly AccessTools.FieldRef<LiquidFuel, int> FuelSpawnTickField =
        AccessTools.FieldRefAccess<LiquidFuel, int>("spawnTick");

    private const int FuelDryOutTicks = 1500;

    private const int RotDamagePerLongTick = 10;

    internal static ref int FuelSpawnTick(LiquidFuel fuel) => ref FuelSpawnTickField(fuel);

    internal static int SettleBase(ULS_LoweredRecord record) =>
        record.settledAtTick >= 0 ? record.settledAtTick : record.loweredAtTick;

    internal static int LoweredDuration(ULS_LoweredRecord record, int now) =>
        record.loweredAtTick < 0 ? 0 : Math.Max(0, now - record.loweredAtTick);

    internal static bool Settle(ULS_LoweredRecord record, Thing thing, int now)
    {
        if (record == null || record.loweredAtTick < 0 || thing is not { Destroyed: false } ||
            ULS_LoweredContents.KindOf(thing) != ULS_LoweredKind.OtherCollectible)
        {
            return false;
        }

        int elapsed = now - SettleBase(record);
        if (elapsed > 0)
        {
            if (thing is Plant plant)
            {
                plant.Age += elapsed;
            }

            if (thing.TryGetComp<CompLifespan>() is { age: >= 0 } lifespan)
            {
                lifespan.age += elapsed;
            }

            record.settledAtTick = now;
        }

        return Expired(thing, now);
    }

    private static bool Expired(Thing thing, int now)
    {
        if (thing is Filth filth)
        {
            if (filth.DisappearAfterTicks != 0 && now - FilthGrowTickField(filth) > filth.DisappearAfterTicks)
            {
                return true;
            }

            if (filth is LiquidFuel fuel && FuelSpawnTickField(fuel) + FuelDryOutTicks < now)
            {
                return true;
            }
        }

        if (thing.TryGetComp<CompDestroyAfterDelay>() is { } delay && delay.spawnTick + delay.Props.delayTicks <= now)
        {
            return true;
        }

        if (thing is Plant plant && plant.def.plant is { LimitedLifespan: true } props)
        {
            int rotTicks = (plant.HitPoints + RotDamagePerLongTick - 1) / RotDamagePerLongTick * GenTicks.TickLongInterval;
            if (plant.Age > props.LifespanTicks + rotTicks)
            {
                return true;
            }
        }

        return thing.TryGetComp<CompLifespan>() is { } lifespan && lifespan.age >= lifespan.Props.lifespanTicks;
    }

    internal static bool ExpireStun(Pawn pawn, ULS_LoweredRecord record, int now)
    {
        StunHandler stunner = pawn.stances?.stunner;
        if (stunner is not { Stunned: true } || stunner.StunTicksLeft <= 0 || record is not { loweredAtTick: >= 0 } ||
            now < record.loweredAtTick + stunner.StunTicksLeft)
        {
            return false;
        }

        stunner.StopStun();
        return true;
    }
}
