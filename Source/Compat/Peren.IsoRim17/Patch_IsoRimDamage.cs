using System;
using System.Reflection;
using HarmonyLib;
using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[ULS_PresentationPatch]
[HarmonyPatch]
internal static class Patch_IsoRimDamage
{
    private static MethodInfo target;
    private static Action<SectionLayer_IsoRimDamage, Building, int> mark;

    [ULS_ScratchBuffer] private static SectionLayer_IsoRimDamage baking;

    private static bool Prepare()
    {
        target = AccessTools.Method(typeof(SectionLayer_IsoRimDamage), "MarkThing", [typeof(Building), typeof(int)]);
        bool missing = false;
        mark = ULS_VisualBinding.Delegate<Action<SectionLayer_IsoRimDamage, Building, int>>(target, () => missing = true);
        if (missing)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_DamageMissing",
                ULS_IsoRimLocate.Member("SectionLayer_IsoRimDamage.MarkThing"));
        }

        return !missing;
    }

    private static MethodBase TargetMethod() => target;

    private static bool Prefix(SectionLayer_IsoRimDamage __instance, Building __0) =>
        ReferenceEquals(__instance, baking) || !ULS_DrawSuppression.InFlight(__0) && !ULS_DrawSuppression.PillarRider(__0);

    internal static int Stamp(Thing thing) => IsoRimMod.Settings.damage3D ? thing.HitPoints : int.MinValue;

    internal static int Count(Thing thing)
    {
        if (mark == null || thing is not Building || !thing.def.useHitPoints || !IsoRimMod.Settings.damage3D)
        {
            return 0;
        }

        int max = thing.MaxHitPoints;
        int area = thing.def.size.x * thing.def.size.z;
        return max <= 0 || thing.HitPoints >= max ? 0 :
            Math.Clamp((int)MathF.Ceiling((1f - (float)thing.HitPoints / max) * (3f + area * 1.5f)), 1, 14);
    }

    internal static void Append(SectionLayer host, Building building, int count)
    {
        var layer = new SectionLayer_IsoRimDamage(building.Map.mapDrawer.SectionAt(building.Position));
        var previous = baking;
        bool tags = CutTags.Enabled, heights = WallBoxes.FullHeights;
        try
        {
            baking = layer;
            CutTags.Enabled = WallBoxes.FullHeights = ShaderCut.On;
            mark(layer, building, count);
            CutTags.Finish(layer);
            host.subMeshes.AddRange(layer.subMeshes);
            layer.subMeshes.Clear();
        }
        finally
        {
            baking = previous;
            CutTags.Enabled = tags;
            WallBoxes.FullHeights = heights;
        }
    }
}
