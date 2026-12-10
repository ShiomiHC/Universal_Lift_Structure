using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[ULS_PresentationPatch]
[HarmonyPatch(typeof(IsoRim.Floors), nameof(IsoRim.Floors.DrawLayer))]
internal static class Patch_IsoRimHeldSunShadowFloorDraw
{
    internal static Action<SectionLayer, Section> DrawSunShadow;

    private static bool Prepare()
    {
        if (DrawSunShadow != null)
        {
            return true;
        }

        if (AccessTools.Method(typeof(IsoRim.Floors), "DrawSunShadow") is not { } method)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_HeldSunShadowFloorDrawMissing",
                ULS_IsoRimLocate.Member("Floors.DrawSunShadow"));
            return false;
        }

        DrawSunShadow = AccessTools.MethodDelegate<Action<SectionLayer, Section>>(method);
        return true;
    }

    private static bool Prefix(SectionLayer layer, ref bool __result)
    {
        if (layer is not SectionLayer_ULS_HeldSunShadows held)
        {
            return true;
        }

        if (held.Visible)
        {
            DrawSunShadow(held, held.OwnerSection);
        }

        __result = false;
        return false;
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(IsoRim.Floors), "DrawHiddenShadow")]
internal static class Patch_IsoRimHeldSunShadowHiddenFloor
{
    private static bool Prepare()
    {
        if (AccessTools.Method(typeof(IsoRim.Floors), "DrawHiddenShadow") == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_HeldSunShadowHiddenFloorMissing",
                ULS_IsoRimLocate.Member("Floors.DrawHiddenShadow"));
            return false;
        }

        return true;
    }

    private static void Postfix(Section section)
    {
        if (Patch_IsoRimHeldSunShadowFloorDraw.DrawSunShadow == null ||
            section.GetLayer(typeof(SectionLayer_ULS_HeldSunShadows)) is not SectionLayer_ULS_HeldSunShadows held ||
            !held.Visible || !IsoRim.Floors.ShadowSlide(section, out _, out _, out _))
        {
            return;
        }

        if (held.Dirty)
        {
            held.Dirty = false;
            held.Regenerate();
        }

        if (IsoRim.Cull.ColumnShadowVisible(section))
        {
            Patch_IsoRimHeldSunShadowFloorDraw.DrawSunShadow(held, section);
        }
    }
}
