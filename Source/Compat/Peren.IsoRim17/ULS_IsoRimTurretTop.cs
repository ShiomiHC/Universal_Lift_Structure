using HarmonyLib;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimTurretTop
{
    private static Vector3 shift;

    internal static void DrawStaged(Map map, ULS_GroupLiftRun run, Building structure, IntVec3 cell, Rot4 rot,
        Vector3 containerOffset)
    {
        if (structure is not Building_TurretGun { Top: { } top } turret || !IsoRimMod.Settings.models3D ||
            !ModelLibrary.TryGet(turret.def, out ModelEntry entry) || entry.top == null)
        {
            return;
        }

        bool spawned = structure.Spawned;
        Vector3 offset;
        if (spawned)
        {
            if (!ULS_PlatformContentDraw.TryGetMapSideDisplacement(map, run, out _, out offset))
            {
                offset = Vector3.zero;
            }
        }
        else
        {
            if (!ULS_IsoRimLiftBake.CanStage())
            {
                return;
            }

            offset = containerOffset;
        }

        ULS_IsoRimLiftBake.StagedThing staged = spawned ? default : ULS_IsoRimLiftBake.StagePose(map, structure, cell, rot);
        shift = offset;
        try
        {
            top.DrawTurret(turret.DrawPos, Vector3.zero, 0f);
        }
        finally
        {
            shift = Vector3.zero;
            if (!spawned)
            {
                ULS_IsoRimLiftBake.UnstagePose(staged);
            }
        }
    }

    [ULS_PresentationPatch(staticAppearance: true)]
    [HarmonyPatch(typeof(DynamicModels), nameof(DynamicModels.Draw))]
    internal static class DrawShift
    {
        private static void Prefix(ref Vector3 position)
        {
            if (shift != Vector3.zero)
            {
                position += new Vector3(shift.x, shift.y * View3D.Squash, shift.z);
            }
        }
    }
}
