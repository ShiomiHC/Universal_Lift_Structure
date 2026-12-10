using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimHalfOpenWalk
{
    internal const float MinSlope = 0.3f;

    internal const float MaxSlope = 0.5f;

    internal const float SlopePerRise = 0.6f;

    internal static float SlopeFor(float rise)
    {
        return Math.Clamp(rise * SlopePerRise, MinSlope, MaxSlope);
    }

    private sealed class MapState
    {
        internal Dictionary<int, float> rise = new();
        internal Dictionary<int, float> scratch = new();
        internal int frame = -1;
        internal int tick = -1;
        internal bool active;
    }

    private readonly ConditionalWeakTable<Map, MapState> states = new();

    internal bool CachesEmpty => !states.Any();

    internal void ClearCaches()
    {
        states.Clear();
    }

    internal float LiftOf(Thing t)
    {
        if (t is not Pawn { Spawned: true } pawn)
        {
            return 0f;
        }

        Map map = pawn.Map;
        if (Current(map).Count == 0)
        {
            return 0f;
        }

        Vector3 drawPos = pawn.DrawPos;
        return HeightAt(map, drawPos.x, drawPos.z);
    }

    internal float HeightAt(Map map, float x, float z)
    {
        Dictionary<int, float> rise = Current(map);
        if (rise.Count == 0)
        {
            return 0f;
        }

        IntVec3 c = new IntVec3((int)MathF.Floor(x), 0, (int)MathF.Floor(z));
        float own = RiseAt(map, rise, c);
        float down = 0f;
        float up = 0f;
        for (int i = 0; i < 8; i++)
        {
            IntVec3 n = c + GenAdj.AdjacentCells[i];
            float other = RiseAt(map, rise, n);
            if (other == own)
            {
                continue;
            }

            float dx = Math.Max(Math.Max(n.x - x, 0f), x - (n.x + 1));
            float dz = Math.Max(Math.Max(n.z - z, 0f), z - (n.z + 1));
            float d = MathF.Sqrt(dx * dx + dz * dz);
            float step = MathF.Abs(own - other);
            float reach = d / SlopeFor(step);
            if (other < own)
            {
                down = Math.Min(down, -step * (1f - Math.Clamp(0.5f + reach, 0f, 1f)));
            }
            else
            {
                up = Math.Max(up, step * Math.Clamp(0.5f - reach, 0f, 1f));
            }
        }

        return Math.Max(0f, own + down + up);
    }

    private static float RiseAt(Map map, Dictionary<int, float> rise, IntVec3 c)
    {
        return c.InBounds(map) && rise.TryGetValue(map.cellIndices.CellToIndex(c), out float value) ? value : 0f;
    }

    private Dictionary<int, float> Current(Map map)
    {
        MapState state = states.GetOrCreateValue(map);
        if (!UnityData.IsInMainThread)
        {
            return state.rise;
        }

        int frame = Time.frameCount;
        int tick = Find.TickManager?.TicksGame ?? 0;
        bool active = ULS_IsoRimTakeover.StaticModelView;
        if (state.frame != frame || state.tick != tick || state.active != active)
        {
            state.frame = frame;
            state.tick = tick;
            state.active = active;
            Dictionary<int, float> next = state.scratch;
            next.Clear();
            if (active)
            {
                Collect(map, next);
            }

            state.scratch = state.rise;
            state.rise = next;
        }

        return state.rise;
    }

    private static void Collect(Map map, Dictionary<int, float> into)
    {
        if (!ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groups, out _) || !groups.LiftRuns.HasAnyLiftRun)
        {
            return;
        }

        ULS_IsoRimLiftPresenter presenter = ULS_IsoRimLiftPresenter.Instance;
        CellRect viewRect = ULS_GroupLiftDraw.CurrentViewRect(map);
        foreach (ULS_GroupLiftRun run in groups.LiftRuns.InFlightLiftRuns)
        {
            if (run.settled || !presenter.Accepts(run) ||
                !ULS_GroupLiftDraw.IsRunInView(groups, run, viewRect, ULS_PlatformPawnDraw.RunViewMargin))
            {
                continue;
            }

            ULS_GroupDrawContext context = ULS_GroupDrawContext.For(map, run);
            if (context.inPillarSegment)
            {
                continue;
            }

            for (int i = 0; i < context.StructureCount; i++)
            {
                ULS_GroupDrawStructure item = context.StructureAt(i);
                float top = presenter.StructureTopAt(context, item.structure);
                foreach (IntVec3 cell in GenAdj.OccupiedRect(item.drawCell, item.drawRot, item.structure.def.Size))
                {
                    if (!context.memberCells.Contains(cell) || !Applies(ULS_PassageRules.Evaluate(map, cell)))
                    {
                        continue;
                    }

                    float deck = presenter.RaisedDeck.IsRaised(map, cell) ? Bridges.Deck : 0f;
                    float rise = top - deck - presenter.PlateSurface.TableLift(map, cell);
                    if (rise > 0f)
                    {
                        into[map.cellIndices.CellToIndex(cell)] = rise;
                    }
                }
            }
        }
    }

    private static bool Applies(in ULS_CellPassage passage)
    {
        return passage.phase is ULS_PassagePhase.Moving or ULS_PassagePhase.Frozen &&
               !passage.inPillarSegment &&
               passage.structureClass is ULS_StructureClass.Partition or ULS_StructureClass.Solid &&
               !passage.openDoorInTransit;
    }
}
