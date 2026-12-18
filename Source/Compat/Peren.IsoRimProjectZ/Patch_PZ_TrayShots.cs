using HarmonyLib;
using ProjectZ.Combat;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimProjectZ;

[HarmonyPatch(typeof(AimFloor), nameof(AimFloor.TryFindShootLineFromTo))]
internal static class Patch_PZ_TrayShots
{
    internal static void Postfix(Verb verb, LocalTargetInfo targ, ShootLine resultingLine, ref bool __result)
    {
        if (__result && AimFloor.IsVirtualCentre(resultingLine.Source, verb.Caster.Map) &&
            ULS_TrayShots.Blocks(verb.Caster, verb.Caster.Position, targ, verb))
        {
            __result = false;
        }
    }
}
