using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimRuinPits
{
    internal const float Depth = 0.20f;

    internal const float FloorEdge = 0.02f;

    internal const float Slope = 0.25f;

    private static readonly Func<ThingDef, bool> doorShows3D =
        ULS_VisualBinding.Delegate<Func<ThingDef, bool>>(AccessTools.Method(typeof(Doors), "Shows3D"),
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_DoorShows3DMissing",
                ULS_IsoRimLocate.Member("Doors.Shows3D")));

    internal static bool DoorShows3D(ThingDef def) => doorShows3D != null && doorShows3D(def);

    private sealed class MapRuins
    {
        internal HashSet<IntVec3> cells = new();
        internal bool valid;
    }

    private readonly ConditionalWeakTable<Map, MapRuins> ruins = new();

    internal readonly Func<Map, IntVec3, bool> IsPitOf;

    internal ULS_IsoRimRuinPits()
    {
        IsPitOf = IsPit;
    }

    private static bool Active => ULS_IsoRimTakeover.Enabled && ULS_IsoRimRuinModel.Ready;

    internal bool CachesEmpty => !ruins.Any();

    internal void ClearCaches()
    {
        ruins.Clear();
    }

    internal void Invalidate(Map map)
    {
        if (ruins.TryGetValue(map, out MapRuins state))
        {
            state.valid = false;
        }
    }

    internal void InvalidateAll()
    {
        foreach (KeyValuePair<Map, MapRuins> pair in ruins)
        {
            pair.Value.valid = false;
        }
    }

    internal bool IsPit(Map map, IntVec3 cell)
    {
        if (!Active || !ULS_RuinPrint.HasRuin(map, cell))
        {
            return false;
        }

        int groundRows = Floors.GroundRowsOf(map);
        return groundRows <= 0 || cell.z < groundRows;
    }

    internal bool HasPits(Map map)
    {
        if (!Active)
        {
            return false;
        }

        foreach (IntVec3 cell in RuinCells(map))
        {
            if (IsPit(map, cell))
            {
                return true;
            }
        }

        return false;
    }

    internal void CollectPits(Map map, List<IntVec3> into)
    {
        if (!Active)
        {
            return;
        }

        foreach (IntVec3 cell in RuinCells(map))
        {
            if (IsPit(map, cell))
            {
                into.Add(cell);
            }
        }
    }

    internal float HeightAt(Map map, float x, float z)
    {
        IntVec3 c = new IntVec3((int)MathF.Floor(x), 0, (int)MathF.Floor(z));
        if (!IsPit(map, c))
        {
            return 0f;
        }

        float nearest = float.MaxValue;
        for (int i = 0; i < 8; i++)
        {
            IntVec3 n = c + GenAdj.AdjacentCells[i];
            if (IsPit(map, n))
            {
                continue;
            }

            float dx = Math.Max(Math.Max(n.x - x, 0f), x - (n.x + 1));
            float dz = Math.Max(Math.Max(n.z - z, 0f), z - (n.z + 1));
            nearest = Math.Min(nearest, MathF.Sqrt(dx * dx + dz * dz));
        }

        return -Depth * Math.Clamp(nearest / Slope, 0f, 1f);
    }

    internal float SinkOf(Thing t)
    {
        if (!View3D.Active || t is not { Spawned: true } || t is Building_ULS_ControllerRuin)
        {
            return 0f;
        }

        Map map = t.Map;
        if (RuinCells(map).Count == 0)
        {
            return 0f;
        }

        if (t is Pawn)
        {
            Vector3 drawPos = t.DrawPos;
            return HeightAt(map, drawPos.x, drawPos.z);
        }

        if (Forms.For(t.def).form is Form3D.Block or Form3D.Ground || t is Building_Door && DoorShows3D(t.def))
        {
            return 0f;
        }

        foreach (IntVec3 cell in t.OccupiedRect())
        {
            if (!IsPit(map, cell))
            {
                return 0f;
            }
        }

        return -Depth;
    }

    private HashSet<IntVec3> RuinCells(Map map)
    {
        MapRuins state = ruins.GetOrCreateValue(map);
        if (state.valid || !UnityData.IsInMainThread)
        {
            return state.cells;
        }

        HashSet<IntVec3> cells = new();
        List<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
        for (int i = 0; i < buildings.Count; i++)
        {
            if (buildings[i] is Building_ULS_ControllerRuin ruin)
            {
                foreach (IntVec3 cell in ruin.OccupiedRect())
                {
                    cells.Add(cell);
                }
            }
        }

        state.cells = cells;
        state.valid = true;
        return cells;
    }
}

[HarmonyPatch(typeof(Bridges), "RampLand")]
internal static class Patch_IsoRimRampLandSkipPit
{
    private static void Postfix(Map map, IntVec3 c, ref bool __result)
    {
        if (__result && View3D.Active && ULS_IsoRimLiftPresenter.Instance.RuinPits.IsPit(map, c))
        {
            __result = false;
        }
    }
}
