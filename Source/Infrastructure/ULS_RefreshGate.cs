namespace Universal_Lift_Structure;

internal sealed class ULS_RefreshGate
{
    internal const int SlowIntervalTicks = GenTicks.TickRareInterval;

    internal const float SlowIntervalSeconds = 1f;

    private readonly float offset;
    private readonly int slowIntervalTicks;
    private int lastTick = int.MinValue;
    private long lastSlot = long.MinValue;

    internal ULS_RefreshGate(int stagger = 0, int slowIntervalTicks = SlowIntervalTicks)
    {
        offset = (stagger & 0x3FF) / 1024f * SlowIntervalSeconds;
        this.slowIntervalTicks = slowIntervalTicks;
    }

    internal bool Due(bool fast)
    {
        int now = Find.TickManager.TicksGame;
        if (now == lastTick)
        {
            return false;
        }

        bool slowPending = !fast && lastTick != int.MinValue && now > lastTick;
        if (slowPending && now - lastTick < slowIntervalTicks)
        {
            return false;
        }

        long slot = (long)Math.Floor((Time.realtimeSinceStartup + offset) / SlowIntervalSeconds);
        if (slowPending && slot == lastSlot)
        {
            return false;
        }

        lastTick = now;
        lastSlot = slot;
        return true;
    }

    internal int EarliestSlowDueTick => lastTick == int.MinValue ? int.MinValue : lastTick + slowIntervalTicks;

    internal float SlowSlotOpensAt =>
        lastSlot == long.MinValue ? float.NegativeInfinity : (lastSlot + 1) * SlowIntervalSeconds - offset;

    internal void Expire()
    {
        lastTick = int.MinValue;
    }
}
