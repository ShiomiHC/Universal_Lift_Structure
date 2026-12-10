using System.Collections.Generic;
using HarmonyLib;
using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimPitPrintSink
{
    private sealed class Entry
    {
        internal SectionLayer layer;
        internal float dy;
        internal int[] counts;
        internal Map map;
    }

    private readonly Stack<Entry> owners = new();

    internal bool CachesEmpty => owners.Count == 0;

    internal void ClearCaches()
    {
        owners.Clear();
    }

    internal void ForgetMap(Map map)
    {
        foreach (Entry entry in owners)
        {
            if (entry != null && ReferenceEquals(entry.map, map))
            {
                owners.Clear();
                return;
            }
        }
    }

    internal bool AfterBegin(SectionLayer layer, Thing t, bool began)
    {
        if (began)
        {
            owners.Push(null);
            return true;
        }

        if (layer == null || t == null || !View3D.Active)
        {
            return false;
        }

        float lift = Bridges.LiftOf(t);
        if (!(lift < 0f))
        {
            return false;
        }

        List<LayerSubMesh> subMeshes = layer.subMeshes;
        int[] counts = new int[subMeshes.Count];
        for (int i = 0; i < subMeshes.Count; i++)
        {
            counts[i] = subMeshes[i].verts.Count;
        }

        owners.Push(new Entry { layer = layer, dy = lift / View3D.Squash, counts = counts, map = t.Map });
        return true;
    }

    internal bool BeforeEnd()
    {
        if (owners.Count == 0)
        {
            return false;
        }

        Entry entry = owners.Pop();
        if (entry == null)
        {
            return false;
        }

        List<LayerSubMesh> subMeshes = entry.layer.subMeshes;
        for (int i = 0; i < subMeshes.Count; i++)
        {
            List<UnityEngine.Vector3> verts = subMeshes[i].verts;
            for (int j = i < entry.counts.Length ? entry.counts[i] : 0; j < verts.Count; j++)
            {
                UnityEngine.Vector3 v = verts[j];
                v.y += entry.dy;
                verts[j] = v;
            }
        }

        return true;
    }
}

[HarmonyPatch(typeof(Bridges), nameof(Bridges.BeginPrint))]
internal static class Patch_IsoRimPitPrintSink_Begin
{
    private static void Postfix(SectionLayer layer, Thing t, ref bool __result)
    {
        __result = ULS_IsoRimLiftPresenter.Instance.PitPrintSink.AfterBegin(layer, t, __result);
    }
}

[HarmonyPatch(typeof(Bridges), nameof(Bridges.EndPrint))]
internal static class Patch_IsoRimPitPrintSink_End
{
    private static bool Prefix()
    {
        return !ULS_IsoRimLiftPresenter.Instance.PitPrintSink.BeforeEnd();
    }
}
