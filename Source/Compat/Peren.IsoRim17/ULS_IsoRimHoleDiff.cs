using System.Collections.Generic;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimHoleDiff
{
    private readonly Dictionary<Map, HashSet<IntVec3>> snapshots = new();

    internal bool CachesEmpty => snapshots.Count == 0;

    internal void ClearCaches()
    {
        snapshots.Clear();
    }

    internal void ForgetMap(Map map)
    {
        snapshots.Remove(map);
    }

    internal void Refresh(Map map, ULS_IsoRimLiftIndex index)
    {
        IReadOnlyCollection<IntVec3> holes = index.HolesOf(map);
        if (!snapshots.TryGetValue(map, out HashSet<IntVec3> snapshot))
        {
            if (holes.Count == 0)
            {
                return;
            }

            snapshot = new HashSet<IntVec3>();
            snapshots[map] = snapshot;
        }
        else if (snapshot.SetEquals(holes))
        {
            return;
        }

        foreach (IntVec3 cell in holes)
        {
            if (!snapshot.Contains(cell))
            {
                DirtyGround(map, cell);
            }
        }

        foreach (IntVec3 cell in snapshot)
        {
            if (!index.IsHole(map, cell))
            {
                DirtyGround(map, cell);
            }
        }

        if (holes.Count == 0)
        {
            snapshots.Remove(map);
            return;
        }

        snapshot.Clear();
        snapshot.UnionWith(holes);
    }

    private static void DirtyGround(Map map, IntVec3 cell)
    {
        if (cell.InBounds(map))
        {
            map.mapDrawer.MapMeshDirty(cell, ULS_LiftRenderView.GroundFlags, regenAdjacentCells: true,
                regenAdjacentSections: false);
        }
    }
}
