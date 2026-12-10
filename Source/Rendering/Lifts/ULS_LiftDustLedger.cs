namespace Universal_Lift_Structure;

internal sealed class ULS_LiftDustLedger
{
    internal const int LifeRing = 256;

    internal readonly int[] expireTick = new int[LifeRing];
    internal readonly int[] expireCount = new int[LifeRing];
    internal int ledgerTick = int.MinValue;
    internal int alive;

    internal int waveTick = int.MinValue;
    internal int waveCandidates;
    internal float processKeepChance = 1f;
}
