using System;
using System.Collections.Generic;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimPillarDraw
{
    private readonly ULS_IsoRimLiftPresenter presenter;

    internal ULS_IsoRimPillarDraw(ULS_IsoRimLiftPresenter presenter)
    {
        this.presenter = presenter;
    }

    private readonly List<ULS_IsoRimLiftBake.Baked> modelBakeScratch = new();
    internal void DrawPillarSegment(ULS_GroupDrawContext context, CellRect viewRect)
    {
        if (!Bridges.Active || !ULS_IsoRimRaisedDeck.WaterRun(context.members))
        {
            return;
        }

        DrawPillarModels(context, viewRect);
    }

    internal void DrawPillarRiders(ULS_GroupDrawContext context, CellRect viewRect)
    {
        if (!Bridges.Active || !ULS_IsoRimRaisedDeck.WaterRun(context.members))
        {
            return;
        }

        ULS_IsoRimRunState state = presenter.StateFor(context.run);
        Map map = context.map;
        CellRect reach = viewRect.ExpandedBy(2);
        foreach (Building_LiftController member in context.members)
        {
            IntVec3 cell = member.Position;
            if (!reach.Contains(cell))
            {
                continue;
            }

            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing.Position != cell ||
                    !ULS_DrawSuppression.TryGetPillarRiderRun(thing, out ULS_GroupLiftRun run) || run != context.run ||
                    !thing.def.seeThroughFog && map.fogGrid.IsFogged(cell))
                {
                    continue;
                }

                float lift = presenter.PlateSurface.TableLift(map, cell);
                using (new ULS_IsoRimLiftScope(lift))
                {
                    DrawPillarRider(context.run, state, thing, lift);
                }
            }
        }
    }

    private void DrawPillarRider(ULS_GroupLiftRun run, ULS_IsoRimRunState state, Thing thing, float lift)
    {
        if (ULS_IsoRimLiftBake.BakesContent(thing))
        {
            if (!state.riderBakes.TryGetValue(thing, out ULS_IsoRimLiftBake.Baked baked) ||
                baked != null && baked.MarksChanged(thing))
            {
                baked?.Dispose();
                baked = ULS_IsoRimLiftBake.TryBake(run, thing, marks: Patch_IsoRimDamage.Count(thing));
                state.riderBakes[thing] = baked;
            }

            if (baked != null)
            {
                baked.Draw(Vector3.zero);
                return;
            }
        }

        if (!ULS_PlatformContentDraw.HasCapturedPrint(thing, run))
        {
            ULS_PlatformContentDraw.CapturePrint(thing, run);
        }

        ULS_PlatformContentDraw.DrawCaptured(thing, run);
    }

    private void DrawPillarModels(ULS_GroupDrawContext context, CellRect viewRect)
    {
        ULS_IsoRimRunState state = presenter.StateFor(context.run);
        ulong key = PillarModelKey(context);
        if (key != state.pillarKey)
        {
            RebuildPillarModels(context, state);
            state.pillarKey = key;
        }

        if (!state.pillarRect.ExpandedBy(1).Overlaps(viewRect))
        {
            return;
        }

        float travel = Bridges.Deck + ULS_IsoRimControllerModel.PartsTop;
        float lift = Bridges.Deck - travel * context.pillarSink01;
        using (new ULS_IsoRimLiftScope(lift))
        {
            foreach ((Mesh mesh, Material material) in state.pillarSinking)
            {
                ULS_IsoRimLiftBake.DrawPart(mesh, Matrix4x4.identity, material);
            }

            if (GlowAboveWater(state, lift) is Mesh glow)
            {
                ULS_IsoRimLiftBake.DrawPart(glow, Matrix4x4.identity, ULS_IsoRimControllerModel.GlowMaterial);
            }
        }

        using (new ULS_IsoRimLiftScope(0f))
        {
            foreach ((Mesh mesh, Material material) in state.pillarFixed)
            {
                ULS_IsoRimLiftBake.DrawPart(mesh, Matrix4x4.identity, material);
            }
        }
    }

    private ulong PillarModelKey(ULS_GroupDrawContext context)
    {
        ulong key = (14695981039346656037UL ^ (ulong)(uint)View3D.Stamp) * 1099511628211UL;
        foreach (Building_LiftController member in context.members)
        {
            foreach (IntVec3 cell in member.OccupiedRect())
            {
                int flags = (ULS_IsoRimPlatformDraw.PlatformPlateDrawable(context.map, member) ? 1 : 0) |
                            (ULS_IsoRimRaisedDeck.Raisable(context.map, cell) ? 2 : 0);
                int colorSlot = -1;
                ULS_ControllerFrame.ResolvePillarCellPrint(context.map, cell, context.groupId,
                    (Building_LiftController _, IntVec3 _, in ULS_ControllerFrame.CellPrint print) =>
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            flags |= (int)print.edges[i] << (2 + i * 2);
                            flags |= (int)print.corners[i] << (10 + i * 2);
                        }

                        flags |= (print.panelSide + 1) << 18 | (print.groupLit ? 1 << 21 : 0) |
                                 (print.usable ? 1 << 22 : 0) | (int)print.look << 23;
                        colorSlot = print.colorSlot;
                    });
                key = (key ^ (ulong)(uint)context.map.cellIndices.CellToIndex(cell)) * 1099511628211UL;
                key = (key ^ (ulong)(uint)flags) * 1099511628211UL;
                key = (key ^ (ulong)(uint)(colorSlot + 1)) * 1099511628211UL;
            }
        }

        return key;
    }

    private void RebuildPillarModels(ULS_GroupDrawContext context, ULS_IsoRimRunState state)
    {
        DisposePillarModels(state);
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        foreach (IntVec3 cell in context.memberCells)
        {
            minX = Math.Min(minX, cell.x);
            minZ = Math.Min(minZ, cell.z);
            maxX = Math.Max(maxX, cell.x);
            maxZ = Math.Max(maxZ, cell.z);
        }

        state.pillarRect = CellRect.FromLimits(minX, minZ, maxX, maxZ);
        BakePillarCells(context, state, state.pillarSinking, sinking: true);
        BakePillarCells(context, state, state.pillarFixed, sinking: false);
    }

    private const float GlowWaterLevel = 0f;

    private Mesh GlowAboveWater(ULS_IsoRimRunState state, float lift)
    {
        if (state.glowTris.Count == 0)
        {
            return null;
        }

        if (lift != state.glowCut)
        {
            ClipAbove(state.glowVerts, state.glowColors, state.glowTris, (GlowWaterLevel - lift) / View3D.Squash);
            state.glowMesh ??= ULS_EngineMeshWriter.NewMesh(ULS_IsoRimLiftBake.PillarModelMeshName);
            ULS_EngineMeshWriter.Write(state.glowMesh, clipVerts, clipTris, colors: clipColors, uv: clipUvs);
            state.glowCut = lift;
            state.glowHasTris = clipTris.Count > 0;
        }

        return state.glowHasTris ? state.glowMesh : null;
    }

    private readonly List<Vector3> clipVerts = new();
    private readonly List<Color32> clipColors = new();
    private readonly List<Vector2> clipUvs = new();
    private readonly List<int> clipTris = new();

    private void ClipAbove(List<Vector3> verts, List<Color32> colors, List<int> tris, float cutY)
    {
        clipVerts.Clear();
        clipColors.Clear();
        clipUvs.Clear();
        clipTris.Clear();
        Span<int> polygon = stackalloc int[4];
        for (int t = 0; t + 2 < tris.Count; t += 3)
        {
            int count = 0;
            for (int k = 0; k < 3; k++)
            {
                int a = tris[t + k], b = tris[t + (k + 1) % 3];
                float da = verts[a].y - cutY, db = verts[b].y - cutY;
                if (da > 0f)
                {
                    polygon[count++] = AddClipVertex(verts[a], colors[a]);
                }

                if (da > 0f != db > 0f)
                {
                    float f = da / (da - db);
                    Color32 ca = colors[a], cb = colors[b];
                    polygon[count++] = AddClipVertex(Vector3.Lerp(verts[a], verts[b], f),
                        new Color32(LerpByte(ca.r, cb.r, f), LerpByte(ca.g, cb.g, f), LerpByte(ca.b, cb.b, f),
                            LerpByte(ca.a, cb.a, f)));
                }
            }

            for (int k = 1; k + 1 < count; k++)
            {
                clipTris.Add(polygon[0]);
                clipTris.Add(polygon[k]);
                clipTris.Add(polygon[k + 1]);
            }
        }
    }

    private int AddClipVertex(Vector3 position, Color32 color)
    {
        clipVerts.Add(position);
        clipColors.Add(color);
        clipUvs.Add(default);
        return clipVerts.Count - 1;
    }

    private static byte LerpByte(byte a, byte b, float f)
    {
        return (byte)MathF.Round(a + (b - a) * f);
    }

    private void BakePillarCells(ULS_GroupDrawContext context, ULS_IsoRimRunState state,
        List<(Mesh mesh, Material material)> into, bool sinking)
    {
        Map map = context.map;
        int groupId = context.groupId;
        Func<IntVec3, bool> sameLevel = neighbor =>
            ULS_Utility.TryGetControllerAt(map, neighbor, out Building_LiftController other) &&
            other.ControllerGroupId == groupId && ULS_IsoRimRaisedDeck.Raisable(map, neighbor);
        ULS_IsoRimLiftBake.Baked baked = ULS_IsoRimLiftBake.BakeParts(
            map.mapDrawer.SectionAt(context.members[0].Position), layer =>
            {
                foreach (Building_LiftController member in context.members)
                {
                    if (!ULS_IsoRimPlatformDraw.PlatformPlateDrawable(map, member))
                    {
                        continue;
                    }

                    foreach (IntVec3 cell in member.OccupiedRect())
                    {
                        if (ULS_IsoRimRaisedDeck.Raisable(map, cell) != sinking)
                        {
                            continue;
                        }

                        ULS_ControllerFrame.ResolvePillarCellPrint(map, cell, context.groupId,
                            (Building_LiftController controller, IntVec3 at, in ULS_ControllerFrame.CellPrint print) =>
                            {
                                ULS_IsoRimControllerModel.PrintCell(layer, controller, at, print,
                                    sinking ? sameLevel : null, null);
                                ULS_IsoRimControllerModel.PrintCellGlow(layer, controller, at, print,
                                    sinking ? sameLevel : null, null, buried: false);
                            });
                    }
                }
            });
        if (baked == null)
        {
            return;
        }

        if (sinking)
        {
            TakeGlow(baked, state);
        }

        modelBakeScratch.Clear();
        modelBakeScratch.Add(baked);
        ULS_IsoRimLiftBake.MergeByMaterial(modelBakeScratch, into, ULS_IsoRimLiftBake.PillarModelMeshName);
        modelBakeScratch.Clear();
        baked.Dispose();
        if (sinking)
        {
            Material glow = ULS_IsoRimControllerModel.GlowMaterial;
            for (int i = into.Count - 1; i >= 0; i--)
            {
                if (into[i].material == glow)
                {
                    into[i].mesh.Dispose();
                    into.RemoveAt(i);
                }
            }
        }
    }

    private static void TakeGlow(ULS_IsoRimLiftBake.Baked baked, ULS_IsoRimRunState state)
    {
        Material glow = ULS_IsoRimControllerModel.GlowMaterial;
        foreach (LayerSubMesh subMesh in baked.SubMeshes)
        {
            if (subMesh.material != glow)
            {
                continue;
            }

            int start = state.glowVerts.Count;
            state.glowVerts.AddRange(subMesh.verts);
            state.glowColors.AddRange(subMesh.colors);
            foreach (int index in subMesh.tris)
            {
                state.glowTris.Add(start + index);
            }
        }
    }

    internal static void DisposePillarModels(ULS_IsoRimRunState state)
    {
        foreach ((Mesh mesh, Material _) in state.pillarSinking)
        {
            mesh.Dispose();
        }

        foreach ((Mesh mesh, Material _) in state.pillarFixed)
        {
            mesh.Dispose();
        }

        state.pillarSinking.Clear();
        state.pillarFixed.Clear();
        state.pillarKey = 0;
        state.glowMesh?.Dispose();
        state.glowMesh = null;
        state.glowVerts.Clear();
        state.glowColors.Clear();
        state.glowTris.Clear();
        state.glowCut = float.NaN;
        state.glowHasTris = false;
    }
}
