using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch]
internal static class Patch_IsoRimCutTransitStructure
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    private const string CuttableName = "Cuttable";
    private const string WorkName = "Work";

    private static bool inCellWork;

    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> releaseScratch = new();

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(Cutaway), CuttableName);
        yield return AccessTools.Method(typeof(IsoCellMap), WorkName);
        yield return AccessTools.Method(typeof(IsoCellMap), nameof(IsoCellMap.TopOf));
        yield return AccessTools.Method(typeof(WallBoxes), nameof(WallBoxes.BlockHeightAt));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        MethodInfo getEdifice = AccessTools.Method(typeof(GridsUtility), nameof(GridsUtility.GetEdifice));
        string replacementName = original.Name switch
        {
            CuttableName => nameof(EdificeForCut),
            WorkName => nameof(EdificeForCellWork),
            _ => nameof(EdificeInCellWork)
        };
        MethodInfo replacement = AccessTools.Method(typeof(Patch_IsoRimCutTransitStructure), replacementName);
        List<int> sites = new List<int>();
        for (int i = 0; i < codes.Count; i++)
        {
            if (codes[i].Calls(getEdifice))
            {
                sites.Add(i);
            }
        }

        if (sites.Count != 1)
        {
            Fallback.MarkMissing();
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_CutTransitSites", ULS_IsoRimLocate.Member(original.DeclaringType?.Name + "." + original.Name));
            return codes;
        }

        codes[sites[0]].operand = replacement;
        return codes;
    }

    private static Building EdificeForCut(IntVec3 c, Map map)
    {
        return c.GetEdifice(map) ?? ContainerSide(map, c);
    }

    private static Building EdificeForCellWork(IntVec3 c, Map map)
    {
        Building edifice = c.GetEdifice(map);
        if (edifice != null)
        {
            return edifice;
        }

        Building structure = ContainerSide(map, c);
        if (structure != null)
        {
            Note(map, c);
        }

        return structure;
    }

    private static Building EdificeInCellWork(IntVec3 c, Map map)
    {
        Building edifice = c.GetEdifice(map);
        return edifice == null && inCellWork ? ContainerSide(map, c) : edifice;
    }

    private static Building ContainerSide(Map map, IntVec3 c)
    {
        return !Fallback.Missing && ULS_IsoRimLiftPresenter.Instance.Index.TryGetContainerSideStructureAt(map, c, out Building structure)
            ? structure
            : null;
    }

    private static void Note(Map map, IntVec3 c)
    {
        Dictionary<Map, HashSet<IntVec3>> substituted = ULS_IsoRimLiftPresenter.Instance.cutSubstituted;
        if (!substituted.TryGetValue(map, out HashSet<IntVec3> cells))
        {
            cells = new HashSet<IntVec3>();
            substituted[map] = cells;
        }

        cells.Add(c);
    }

    [HarmonyPatch(typeof(IsoCellMap), WorkName)]
    internal static class CellWorkScope
    {
        private static void Prefix(out bool __state)
        {
            __state = inCellWork;
            inCellWork = true;
        }

        private static void Finalizer(bool __state)
        {
            inCellWork = __state;
        }
    }

    [HarmonyPatch(typeof(IsoCellMap), nameof(IsoCellMap.Update))]
    internal static class ReleaseBeforeUpdate
    {
        private static void Prefix(IsoCellMap __instance)
        {
            Map map = __instance.map;
            Dictionary<Map, HashSet<IntVec3>> substituted = ULS_IsoRimLiftPresenter.Instance.cutSubstituted;
            if (map == null || !substituted.TryGetValue(map, out HashSet<IntVec3> cells))
            {
                return;
            }

            ULS_IsoRimLiftIndex index = ULS_IsoRimLiftPresenter.Instance.Index;
            releaseScratch.Clear();
            foreach (IntVec3 c in cells)
            {
                if (Fallback.Missing || !index.TryGetContainerSideStructureAt(map, c, out _))
                {
                    releaseScratch.Add(c);
                }
            }

            foreach (IntVec3 c in releaseScratch)
            {
                cells.Remove(c);
                IsoCellMap.Dirty(map, CellRect.SingleCell(c));
            }

            releaseScratch.Clear();
            if (cells.Count == 0)
            {
                substituted.Remove(map);
            }
        }
    }
}
