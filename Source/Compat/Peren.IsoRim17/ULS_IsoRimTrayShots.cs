using System;
using System.Collections.Generic;
using IsoRim;
using RimWorld;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimTrayShots
{
    private static int generation;
    private readonly int version = generation;
    private readonly int stamp;
    private readonly Dictionary<Thing, (float height, float muzzle)> models = new();
    private readonly Dictionary<Pawn, (int pose, float sink)> pawns = new();

    private ULS_IsoRimTrayShots(int stamp) => this.stamp = stamp;

    internal static void Invalidate() => generation++;

    internal static (float drop, float muzzleHeight) Measure(ULS_GroupLiftRun run, Thing thing, float visible01)
    {
        if (!ULS_IsoRimMod.Settings.trayShotsByModel || !IsoRimMod.Settings.models3D ||
            !ULS_IsoRimOverhang.CanMeasureModel)
        {
            return ULS_TrayShots.Measure2D(run, thing, visible01);
        }

        bool temporary = !View3D.Active;
        try
        {
            View3D.Active = true;
            int stamp = temporary ? ULS_IsoRimOverhang.StateSignature() : View3D.Stamp;
            if (run.shotMeasure.cache is not ULS_IsoRimTrayShots cache || cache.version != generation ||
                cache.stamp != stamp)
            {
                run.shotMeasure.cache = cache = new ULS_IsoRimTrayShots(stamp);
            }

            return cache.MeasureInView(run, thing, visible01);
        }
        finally
        {
            if (temporary)
            {
                ULS_IsoRimOverhang.EndTemporaryView();
            }
        }
    }

    private (float drop, float muzzleHeight) MeasureInView(ULS_GroupLiftRun run, Thing thing, float visible01)
    {
        float flat = ULS_GroupSinkSources.MaxStructureSinkPerHiddenUnit(run,
            ULS_LiftClipRenderer.DefaultSinkPerHiddenUnit, out _);
        if (thing is Pawn pawn)
        {
            int pose = ULS_GroupSinkSources.SinkPoseKey(pawn);
            if (!pawns.TryGetValue(pawn, out var entry) || pose != entry.pose)
            {
                pawns[pawn] = entry = (pose, ULS_GroupSinkSources.PawnSinkEnvelope(pawn, out _));
            }

            flat = Math.Max(flat, entry.sink);
        }
        else if (thing != null && !(thing is Building building && run.StructureSet.Contains(building)))
        {
            flat = Math.Max(flat, ULS_GroupSinkSources.CandidateSink(thing.Map, thing, out _));
        }

        const float travel = 1f - ULS_LiftClipRenderer.LoweredLevel;
        float depth = flat * travel;
        foreach (Building structure in run.StructureSet)
        {
            depth = Math.Max(depth, Model(structure).height);
        }

        depth = ULS_IsoRimSinkDepth.CapToStorey(run, depth + ULS_IsoRimSinkDepth.Clearance,
            includeRestDepth: false);
        float muzzle = thing switch
        {
            null => 0.1f,
            Pawn vehicle when ULS_VehicleCompatHooks.IsVehicle?.Invoke(vehicle) == true => 0.84f,
            Pawn human when human.RaceProps.Humanlike =>
                human.Downed || human.GetPosture() != PawnPosture.Standing ? 0.2f : 0.525f,
            Pawn other => 0.6f * (0.35f + 0.45f * other.BodySize),
            _ => Model(thing).muzzle
        };
        return (depth * ((1f - visible01) / travel), muzzle);
    }

    private (float height, float muzzle) Model(Thing thing)
    {
        if (models.TryGetValue(thing, out var entry))
        {
            return entry;
        }

        float height = ULS_IsoRimSinkDepth.HeightOf(thing);
        float muzzle = thing is Building_Turret
            ? Projectiles.MuzzleHeight(thing)
            : Math.Clamp(height * 0.5f, 0.1f, 1.5f);
        return models[thing] = (height, muzzle);
    }
}
