using System.Collections.Generic;
using HarmonyLib;
using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class Patch_IsoRimStateModelOutlines
{
    private static ModContentPack content;

    internal static void Apply(ModContentPack uls)
    {
        content = uls;
        new Harmony(ULS_IsoRimCompat.HarmonyId).Patch(AccessTools.Method(typeof(ModelLibrary), "MakeEntry"),
            postfix: new HarmonyMethod(typeof(Patch_IsoRimStateModelOutlines), nameof(Postfix)));
    }

    private static void Postfix(ModelEntry __result)
    {
        IsoRim.ModelDef def = __result.def;
        if (__result.byState == null || def.outlineMinSize <= 0f || def.modContentPack != content)
        {
            return;
        }

        foreach (string state in new List<string>(__result.byState.Keys))
        {
            __result.byState[state] = ObjLoader.WithoutSmallOutlines(__result.byState[state], def.outlineMinSize);
        }
    }
}

internal sealed class ULS_IsoRimEarlyPatches : Mod
{
    public ULS_IsoRimEarlyPatches(ModContentPack content) : base(content)
    {
        Patch_IsoRimStateModelOutlines.Apply(content);
    }
}
