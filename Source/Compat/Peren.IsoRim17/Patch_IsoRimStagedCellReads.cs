using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using IsoRim;
using RimWorld;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimStagedCells
{
    private readonly record struct Entry(Thing thing, int refs);

    [ULS_ScratchBuffer]
    private static readonly Dictionary<(Map map, int cell), List<Entry>> staged = new();

    [ULS_ScratchBuffer]
    private static readonly Stack<List<Entry>> spare = new();

    internal static bool Any => staged.Count > 0;

    internal static void Add(Map map, int cell, Thing thing)
    {
        if (!staged.TryGetValue((map, cell), out List<Entry> entries))
        {
            entries = spare.Count > 0 ? spare.Pop() : new List<Entry>();
            staged.Add((map, cell), entries);
        }

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].thing == thing)
            {
                entries[i] = entries[i] with { refs = entries[i].refs + 1 };
                return;
            }
        }

        entries.Add(new Entry(thing, 1));
    }

    internal static void Remove(Map map, int cell, Thing thing)
    {
        if (!staged.TryGetValue((map, cell), out List<Entry> entries))
        {
            return;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].thing != thing)
            {
                continue;
            }

            if (entries[i].refs > 1)
            {
                entries[i] = entries[i] with { refs = entries[i].refs - 1 };
            }
            else
            {
                entries.RemoveAt(i);
            }

            break;
        }

        if (entries.Count == 0)
        {
            staged.Remove((map, cell));
            spare.Push(entries);
        }
    }

    private static List<Entry> At(IntVec3 c, Map map)
    {
        if (staged.Count == 0 || !UnityData.IsInMainThread || !c.InBounds(map))
        {
            return null;
        }

        return staged.TryGetValue((map, map.cellIndices.CellToIndex(c)), out List<Entry> entries) ? entries : null;
    }

    internal static int GetItemCount(IntVec3 c, Map map)
    {
        List<Entry> entries = At(c, map);
        if (entries == null)
        {
            return c.GetItemCount(map);
        }

        int count = 0;
        foreach (Entry entry in entries)
        {
            if (entry.thing.def.category == ThingCategory.Item)
            {
                count++;
            }
        }

        return count;
    }

    internal static List<Thing> GetThingList(IntVec3 c, Map map)
    {
        List<Entry> entries = At(c, map);
        if (entries == null)
        {
            return c.GetThingList(map);
        }

        List<Thing> view = new List<Thing>(entries.Count);
        foreach (Entry entry in entries)
        {
            view.Add(entry.thing);
        }

        return view;
    }

    internal static bool TryGetEdifice(IntVec3 c, Map map, out Building edifice)
    {
        edifice = null;
        List<Entry> entries = At(c, map);
        if (entries == null)
        {
            return false;
        }

        foreach (Entry entry in entries)
        {
            if (entry.thing is Building building && building.def.IsEdifice())
            {
                edifice = building;
                break;
            }
        }

        return true;
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(GridsUtility), nameof(GridsUtility.GetEdifice))]
internal static class Patch_IsoRimStagedEdifice
{
    private static bool Prefix(IntVec3 c, Map map, ref Building __result)
    {
        if (!ULS_IsoRimStagedCells.Any)
        {
            return true;
        }

        if (ULS_IsoRimStagedCells.TryGetEdifice(c, map, out Building edifice))
        {
            __result = edifice;
            return false;
        }

        return true;
    }
}

[ULS_PresentationPatch]
[HarmonyPatch]
internal static class Patch_IsoRimStagedCellReads
{
    private static MethodInfo itemCount;

    private static MethodInfo thingList;

    private static IEnumerable<(MethodBase method, string name, bool isoRim)> Candidates()
    {
        yield return (AccessTools.Method(typeof(GenThing), "ItemCenterAt", new[] { typeof(Thing) }), "GenThing.ItemCenterAt", false);
        yield return (AccessTools.GetDeclaredMethods(typeof(GenThing)).FirstOrDefault(m => m.Name.StartsWith("<ItemCenterAt>g__GetAdjacencyOffset")),
            "GenThing.ItemCenterAt.GetAdjacencyOffset", false);
        yield return (AccessTools.Method(typeof(GenLabel), nameof(GenLabel.MultipleItemsPerCellDrawn), new[] { typeof(Thing) }),
            "GenLabel.MultipleItemsPerCellDrawn", false);
        yield return (AccessTools.Method(typeof(Graphic_RandomRotated), "GetRotInRack", new[] { typeof(Thing), typeof(ThingDef), typeof(IntVec3) }),
            "Graphic_RandomRotated.GetRotInRack", false);
        yield return (AccessTools.Method(typeof(ItemShelves), "Count", new[] { typeof(Thing), typeof(int).MakeByRefType(), typeof(int).MakeByRefType() }),
            "ItemShelves.Count", true);
    }

    private static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        itemCount = AccessTools.Method(typeof(GridsUtility), nameof(GridsUtility.GetItemCount), new[] { typeof(IntVec3), typeof(Map) });
        thingList = AccessTools.Method(typeof(GridsUtility), nameof(GridsUtility.GetThingList), new[] { typeof(IntVec3), typeof(Map) });
        if (itemCount == null || thingList == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_StagedCellReadMissing",
                ULS_LogLocate.VanillaMember(itemCount == null ? "GridsUtility.GetItemCount" : "GridsUtility.GetThingList"));
            return false;
        }

        bool any = false;
        foreach ((MethodBase method, string name, bool isoRim) in Candidates())
        {
            if (method != null)
            {
                any = true;
                continue;
            }

            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_StagedCellReadMissing",
                isoRim ? ULS_IsoRimLocate.Member(name) : ULS_LogLocate.VanillaMember(name));
        }

        return any;
    }

    private static IEnumerable<MethodBase> TargetMethods()
    {
        return Candidates().Select(c => c.method).Where(m => m != null);
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        int replaced = 0;
        foreach (CodeInstruction code in codes)
        {
            if (code.Calls(itemCount))
            {
                code.operand = AccessTools.Method(typeof(ULS_IsoRimStagedCells), nameof(ULS_IsoRimStagedCells.GetItemCount));
                replaced++;
            }
            else if (code.Calls(thingList))
            {
                code.operand = AccessTools.Method(typeof(ULS_IsoRimStagedCells), nameof(ULS_IsoRimStagedCells.GetThingList));
                replaced++;
            }
        }

        if (replaced == 0)
        {
            ULS_LogText.Part site = ULS_LogText.Fragment("ULS_Log_Frag_IsoRim_StagedCellReadSite");
            string name = original.DeclaringType?.Name + "." + original.Name;
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_StagedCellReadMissing",
                original.DeclaringType == typeof(ItemShelves)
                    ? ULS_IsoRimLocate.Site(name, site)
                    : ULS_LogLocate.VanillaSite(name, site));
        }

        return codes;
    }
}
