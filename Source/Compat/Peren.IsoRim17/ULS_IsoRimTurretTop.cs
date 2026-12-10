using HarmonyLib;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimTurretTop
{
    private static Vector3 shift;

    internal static bool DrawStaged(Map map, ULS_GroupLiftRun run, Building structure, IntVec3 cell, Rot4 rot,
        Vector3 containerOffset)
    {
        if (structure is not Building_TurretGun { Top: { } top } turret)
        {
            return true;
        }

        if (!HasTopModel(structure))
        {
            return false;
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
                return true;
            }

            offset = containerOffset;
        }

        ULS_IsoRimLiftBake.StagedThing staged = spawned ? default : ULS_IsoRimLiftBake.StagePose(map, structure, cell, rot);
        shift = offset;
        try
        {
            ULS_LiftClipRenderer.TurretRecoil(turret, top, out Vector3 recoilOffset, out float recoilAngle);
            top.DrawTurret(turret.DrawPos, recoilOffset, recoilAngle);
        }
        finally
        {
            shift = Vector3.zero;
            if (!spawned)
            {
                ULS_IsoRimLiftBake.UnstagePose(staged);
            }
        }

        return true;
    }

    internal static bool HasTopModel(Building structure)
    {
        return structure is Building_TurretGun { Top: not null } turret && IsoRimMod.Settings.models3D &&
               ModelLibrary.TryGet(turret.def, out ModelEntry entry) && entry.top != null;
    }

    internal static void DrawForGhost(Building_TurretGun turret)
    {
        turret.Top.DrawTurret(turret.DrawPos, Vector3.zero, 0f);
    }

    [ULS_PresentationPatch]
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
