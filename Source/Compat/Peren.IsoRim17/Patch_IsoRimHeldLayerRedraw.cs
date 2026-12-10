using System;
using System.Reflection;
using HarmonyLib;
using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[HarmonyPatch(typeof(IsoRim.MapSections), nameof(IsoRim.MapSections.QueueAll))]
internal static class Patch_IsoRimQueueAllHeldThings
{
    private static void Postfix(Map map, Type layer, bool onScreenFirst, bool borderOnly)
    {
        if (layer != null && layer == IsoRim.MapSections.ThingsLayer)
        {
            IsoRim.MapSections.QueueAll(map, typeof(SectionLayer_ULS_HeldThings), onScreenFirst, borderOnly);
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch]
internal static class Patch_IsoRimWallCutawayHeldThings
{
    private static MethodBase target;

    private static bool Prepare()
    {
        target = AccessTools.Method(typeof(IsoRim.MapSections), "QueueWallCutaway", new[] { typeof(Map) });
        if (target == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_HeldWallCutawayMissing",
                ULS_IsoRimLocate.Member("MapSections.QueueWallCutaway"));
            return false;
        }

        return true;
    }

    private static MethodBase TargetMethod() => target;

    private static void Postfix(Map map)
    {
        if (!IsoRimMod.Settings.texturedWalls)
        {
            IsoRim.MapSections.QueueAll(map, typeof(SectionLayer_ULS_HeldThings), onScreenFirst: true);
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch]
internal static class Patch_IsoRimCutawayRedrawHeldThings
{
    private static MethodBase target;

    private static bool Prepare()
    {
        target = AccessTools.Method(typeof(IsoRim.Cutaway), "Redraw", new[] { typeof(Map), typeof(IntVec3), typeof(bool) });
        if (target == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_HeldCutawayRedrawMissing",
                ULS_IsoRimLocate.Member("Cutaway.Redraw"));
            return false;
        }

        return true;
    }

    private static MethodBase TargetMethod() => target;

    private static void Postfix(Map map, IntVec3 cell, bool thingsOnly)
    {
        if (thingsOnly && map?.mapDrawer != null && cell.InBounds(map))
        {
            map.mapDrawer.SectionAt(cell).GetLayer(typeof(SectionLayer_ULS_HeldThings))?.Regenerate();
        }
    }
}
