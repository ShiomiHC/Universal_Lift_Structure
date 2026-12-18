namespace Universal_Lift_Structure;

internal static class ULS_TrayShots
{
    internal static Func<ULS_GroupLiftRun, Thing, float, (float drop, float muzzleHeight)> Measure;

    internal sealed class MeasureCacheSlot
    {
        internal object cache;
    }

    internal static bool Blocks(Thing shooter, IntVec3 root, LocalTargetInfo target, Verb verb = null)
    {
        if (!UniversalLiftStructureMod.Settings.wellBlocksShots ||
            !ULS_MapComps.TryGet(shooter.Map, out var groups, out _) || !groups.LiftRuns.HasAnyLiftRun)
        {
            return false;
        }

        if (verb != null && (verb is Verb_Jump or Verb_CastAbilityJump || !verb.verbProps.requireLineOfSight ||
                             verb.verbProps.IsMeleeAttack))
        {
            return false;
        }

        int now = Find.TickManager.TicksGame;
        ULS_GroupLiftRun from = TrayAt(groups, root, shooter, now);
        ULS_GroupLiftRun to = TrayAt(groups, target.Cell, target.Thing, now);
        if (from == to || verb != null && verb.EffectiveRange <= 1.42f)
        {
            return false;
        }

        return BelowGround(from, shooter, now) || BelowGround(to, target.Thing, now);
    }

    private static ULS_GroupLiftRun TrayAt(ULS_ControllerGroupMapComponent groups, IntVec3 cell, Thing thing, int now)
    {
        if (!cell.InBounds(groups.map) || groups.PassageControllerAt(cell) is not { } controller ||
            groups.LiftRuns.TryGetLiftRun(controller.ControllerGroupId) is not { } run || !run.CellExposed(cell, now))
        {
            return null;
        }

        if (thing == null)
        {
            return run;
        }

        if (!run.OnMap(thing))
        {
            return null;
        }

        if (thing is Building building && run.StructureSet.Contains(building))
        {
            return run.FootprintExposed(building, now) ? run : null;
        }

        if (thing is Pawn && cell != thing.Position)
        {
            CellRect footprint = GenAdj.OccupiedRect(cell, thing.Rotation, thing.def.size);
            return ULS_LoweredContents.WouldCollectDef(thing.def) && run.FootprintExposed(footprint, now) &&
                   !groups.CoverDrop.IsLandingConflict(thing, footprint) ? run : null;
        }

        return groups.CoverDrop.IsTrayBound(thing, run, now) ? run : null;
    }

    private static bool BelowGround(ULS_GroupLiftRun run, Thing thing, int now)
    {
        if (run == null)
        {
            return false;
        }

        if (run.StructureHeight01(now) <= 0f)
        {
            return true;
        }

        float visible01 = run.StructureVisible01(now);
        var (drop, muzzleHeight) = Measure?.Invoke(run, thing, visible01) ?? Measure2D(run, thing, visible01);
        return drop > muzzleHeight;
    }

    internal static (float drop, float muzzleHeight) Measure2D(ULS_GroupLiftRun run, Thing thing, float visible01)
    {
        float sink = ULS_GroupSinkSources.MaxStructureSinkPerHiddenUnit(run,
            ULS_LiftClipRenderer.DefaultSinkPerHiddenUnit, out _);
        float height = thing switch
        {
            null => 0.08f,
            Building_Turret => 0.7f,
            Pawn pawn when ULS_VehicleCompatHooks.IsVehicle?.Invoke(pawn) == true => 0.7f,
            Pawn pawn when pawn.RaceProps.Humanlike =>
                pawn.Downed || pawn.GetPosture() != PawnPosture.Standing ? 0.17f : 0.44f,
            Pawn pawn => 0.5f * (0.35f + 0.45f * pawn.BodySize),
            _ => Math.Max(0.08f, thing.def.fillPercent * 0.5f)
        };
        return ((1f - visible01) * sink * ULS_LiftClipRenderer.DepthPerSinkCell, height);
    }
}
