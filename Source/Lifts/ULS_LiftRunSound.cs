using Verse.Sound;

namespace Universal_Lift_Structure;

internal sealed class ULS_LiftRunSound
{
    private readonly ULS_ControllerGroupMapComponent groupComp;

    internal ULS_LiftRunSound(ULS_ControllerGroupMapComponent groupComp)
    {
        this.groupComp = groupComp;
    }

    private const float FullTierSeconds = 0.75f;

    private const float LoopTierSeconds = 0.35f;

    private const int MaxLoopRuns = 4;

    private readonly List<(ULS_GroupLiftRun run, int distanceSquared)> loopRuns = new();
    private int loopRunsTick = -1;

    internal void StartRunSound(ULS_GroupLiftRun run, bool playStart)
    {
        StopRunSound(run, playStop: false);
        if (playStart)
        {
            run.soundTier = SoundTierFor(run.RemainingTicks(Find.TickManager.TicksGame));
        }

        if (LiftSoundMuted || !AudibleHere)
        {
            return;
        }

        Building_LiftController anchor = PickSoundAnchor(run);
        if (anchor == null)
        {
            return;
        }

        if (playStart && run.soundTier == ULS_LiftSoundTier.Full)
        {
            ULS_SoundDefOf.ULS_Lift_Start.PlayOneShot(SoundInfo.InMap(anchor));
        }

        if (run.soundTier != ULS_LiftSoundTier.StopOnly && HasFreeLoopSlot())
        {
            run.ambience = ULS_SoundDefOf.ULS_Lift_Ambience.TrySpawnSustainer(
                SoundInfo.InMap(anchor, MaintenanceType.PerTick));
        }
    }

    internal void StopRunSound(ULS_GroupLiftRun run, bool playStop)
    {
        EndRunLoop(run);
        Building_LiftController anchor = playStop ? PickSoundAnchor(run) : null;
        run.soundAnchor = null;
        if (anchor != null && !LiftSoundMuted && AudibleHere)
        {
            ULS_SoundDefOf.ULS_Lift_End.PlayOneShot(SoundInfo.InMap(anchor));
        }
    }

    internal void MaintainRunSound(ULS_GroupLiftRun run)
    {
        if (run.soundTier == ULS_LiftSoundTier.StopOnly)
        {
            return;
        }

        if (LiftSoundMuted || !AudibleHere)
        {
            StopRunSound(run, playStop: false);
            return;
        }

        if (!IsLoopRun(run))
        {
            EndRunLoop(run);
            return;
        }

        if (run.ambience == null || run.ambience.Ended)
        {
            StartRunSound(run, playStart: false);
            return;
        }

        run.ambience.Maintain();
    }

    private static void EndRunLoop(ULS_GroupLiftRun run)
    {
        if (run.ambience is { Ended: false })
        {
            run.ambience.End();
        }

        run.ambience = null;
    }

    private bool HasFreeLoopSlot()
    {
        int live = 0;
        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
        {
            if (run.ambience is { Ended: false } && ++live >= MaxLoopRuns)
            {
                return false;
            }
        }

        return true;
    }

    private bool IsLoopRun(ULS_GroupLiftRun run)
    {
        int now = Find.TickManager.TicksGame;
        if (loopRunsTick != now)
        {
            loopRunsTick = now;
            SelectLoopRuns();
        }

        return LoopRunsContain(run);
    }

    private bool LoopRunsContain(ULS_GroupLiftRun run)
    {
        for (int i = 0; i < loopRuns.Count; i++)
        {
            if (ReferenceEquals(loopRuns[i].run, run))
            {
                return true;
            }
        }

        return false;
    }

    private void SelectLoopRuns()
    {
        loopRuns.Clear();
        IntVec3 camera = Find.CameraDriver.MapPosition;
        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
        {
            if (run.settled || run.frozen || run.held || run.soundTier == ULS_LiftSoundTier.StopOnly ||
                PickSoundAnchor(run) is not { } anchor)
            {
                continue;
            }

            int distance = (anchor.Position - camera).LengthHorizontalSquared;
            int at = loopRuns.Count;
            while (at > 0 && loopRuns[at - 1].distanceSquared > distance)
            {
                at--;
            }

            if (at >= MaxLoopRuns)
            {
                continue;
            }

            loopRuns.Insert(at, (run, distance));
            if (loopRuns.Count > MaxLoopRuns)
            {
                loopRuns.RemoveAt(MaxLoopRuns);
            }
        }

        foreach (ULS_GroupLiftRun run in groupComp.LiftRuns.InFlightLiftRuns)
        {
            if (run.ambience != null && !LoopRunsContain(run))
            {
                EndRunLoop(run);
            }
        }
    }

    internal static ULS_LiftSoundTier SoundTierFor(int remainingTicks)
    {
        float rate = Find.TickManager.TickRateMultiplier;
        float seconds = remainingTicks / (GenTicks.TicksPerRealSecond * (rate > 0f ? rate : 1f));
        return seconds >= FullTierSeconds ? ULS_LiftSoundTier.Full
            : seconds >= LoopTierSeconds ? ULS_LiftSoundTier.NoStart
            : ULS_LiftSoundTier.StopOnly;
    }

    private static Building_LiftController PickSoundAnchor(ULS_GroupLiftRun run)
    {
        if (run.soundAnchor is { Spawned: true })
        {
            return run.soundAnchor;
        }

        run.soundAnchor = null;
        for (int i = 0; i < run.members.Count; i++)
        {
            if (run.members[i] is { Spawned: true } member)
            {
                run.soundAnchor = member;
                break;
            }
        }

        return run.soundAnchor;
    }

    private static bool LiftSoundMuted => !ULS_LiftPresentation.SoundActive;

    private bool AudibleHere => SoundDefHelper.CorrectContextNow(ULS_SoundDefOf.ULS_Lift_Ambience, groupComp.map);

    internal void ReselectRunSoundAnchor(ULS_GroupLiftRun run)
    {
        if (run.soundAnchor is { Spawned: true } anchor && run.members.Contains(anchor))
        {
            return;
        }

        StopRunSound(run, playStop: false);
        if (!run.held)
        {
            StartRunSound(run, playStart: false);
        }
    }
}

internal enum ULS_LiftSoundTier : byte
{
    Full,
    NoStart,
    StopOnly
}
