using System;
using System.Collections.Generic;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[StaticConstructorOnStartup]
internal sealed class ULS_IsoRimPlatformDraw
{
    private readonly ULS_IsoRimLiftPresenter presenter;

    internal ULS_IsoRimPlatformDraw(ULS_IsoRimLiftPresenter presenter)
    {
        this.presenter = presenter;
    }

    private readonly List<ULS_IsoRimLiftBake.Baked> modelBakeScratch = new();
    private const float WallFootReach = 0.3f;
    private const float WallFootDark = 0.32f;
    private const float WallFootLift = ULS_ControllerFrame.CoverPlateLift + 0.002f;

    private const float WallFootFullDepth = 1f;
    private const int WallFootLevels = 32;

    private static readonly Material[] wallFootMaterials = new Material[WallFootLevels];

    internal void DrawPlatformModels(ULS_GroupDrawContext context, ULS_IsoRimRunState state, CellRect viewRect)
    {
        ulong key = PlatformModelKey(context);
        if (key != state.platformModelKey)
        {
            RebuildPlatformModels(context, state);
            state.platformModelKey = key;
        }

        if (!state.memberRect.Overlaps(viewRect))
        {
            return;
        }

        Matrix4x4 matrix = Matrix4x4.Translate(context.motion.offset);
        using (new ULS_IsoRimLiftScope(state.trayRise))
        {
            bool recorded = false;
            foreach ((Mesh mesh, Material material) in state.platformModel)
            {
                if (ULS_IsoRimShipFlightCapture.Note(mesh, matrix, material))
                {
                    recorded = true;
                    continue;
                }

                ULS_MeshDraw.Draw(mesh, matrix, material, ULS_ClipBuffer.None);
            }

            if (recorded)
            {
                return;
            }

            foreach ((Mesh mesh, Material mark) in state.platformMarks)
            {
                ULS_MeshDraw.Draw(mesh, matrix, mark, ULS_ClipBuffer.None);
            }
        }
    }

    internal ulong PlatformModelKey(ULS_GroupDrawContext context)
    {
        Span<ULS_ControllerFrame.EdgeKind> edges = stackalloc ULS_ControllerFrame.EdgeKind[4];
        Span<ULS_ControllerFrame.CornerKind> corners = stackalloc ULS_ControllerFrame.CornerKind[4];
        ulong key = (14695981039346656037UL ^ (ulong)(uint)View3D.Stamp) * 1099511628211UL;
        foreach (Building_LiftController member in context.members)
        {
            int flags = (PlatformPlateDrawable(context.map, member) ? 1 : 0) |
                        (presenter.RaisedDeck.IsRaised(context.map, member.Position) ? 1 << 9 : 0);
            ULS_ControllerFrame.Classify(context.map, member.Position, member.ControllerGroupId, edges, corners);
            for (int i = 0; i < 4; i++)
            {
                flags |= (int)edges[i] << (1 + i * 2);
            }

            flags |= ULS_ControllerFrame.SeamCornerMask(context.map, member.Position, member.ControllerGroupId, edges,
                corners) << 10;

            key = (key ^ (ulong)(uint)context.map.cellIndices.CellToIndex(member.Position)) * 1099511628211UL;
            key = (key ^ (ulong)(uint)flags) * 1099511628211UL;
        }

        return key;
    }

    private void RebuildPlatformModels(ULS_GroupDrawContext context, ULS_IsoRimRunState state)
    {
        DisposePlatformModels(state);
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        foreach (Building_LiftController member in context.members)
        {
            IntVec3 cell = member.Position;
            minX = Math.Min(minX, cell.x);
            minZ = Math.Min(minZ, cell.z);
            maxX = Math.Max(maxX, cell.x);
            maxZ = Math.Max(maxZ, cell.z);
        }

        state.memberRect = CellRect.FromLimits(minX, minZ, maxX, maxZ);
        Map map = context.map;
        ULS_IsoRimLiftBake.Baked baked = ULS_IsoRimLiftBake.BakeParts(
            map.mapDrawer.SectionAt(context.members[0].Position), layer =>
            {
                Span<ULS_ControllerFrame.EdgeKind> edges = stackalloc ULS_ControllerFrame.EdgeKind[4];
                Span<ULS_ControllerFrame.CornerKind> corners = stackalloc ULS_ControllerFrame.CornerKind[4];
                foreach (Building_LiftController member in context.members)
                {
                    if (!PlatformPlateDrawable(map, member))
                    {
                        continue;
                    }

                    ULS_ControllerFrame.Classify(map, member.Position, member.ControllerGroupId, edges, corners);
                    ULS_IsoRimControllerModel.WriteCellParts(layer, member,
                        ULS_IsoRimControllerModel.Center(member.Position), edges,
                        ULS_ControllerFrame.SeamCornerMask(map, member.Position, member.ControllerGroupId, edges, corners),
                        covered: false,
                        presenter.DeckLift(map, member.Position), ULS_AutoGroupUtility.IsAutoControllerDef(member.def));
                }
            });
        if (baked == null)
        {
            return;
        }

        modelBakeScratch.Clear();
        modelBakeScratch.Add(baked);
        ULS_IsoRimLiftBake.MergeByMaterial(modelBakeScratch, state.platformModel, ULS_IsoRimLiftBake.PlatformModelMeshName);
        ULS_IsoRimLiftBake.MergeMarks(modelBakeScratch, state.platformMarks, ULS_IsoRimLiftBake.PlatformMarkMeshName);
        modelBakeScratch.Clear();
        baked.Dispose();
    }

    internal static void DisposePlatformModels(ULS_IsoRimRunState state)
    {
        foreach ((Mesh mesh, Material _) in state.platformModel)
        {
            mesh.Dispose();
        }

        foreach ((Mesh mesh, Material _) in state.platformMarks)
        {
            mesh.Dispose();
        }

        state.platformModel.Clear();
        state.platformMarks.Clear();
        state.platformModelKey = 0;
    }

    internal static bool PlatformPlateDrawable(Map map, Building_LiftController member)
    {
        return ULS_GroupLiftDraw.CellDrawable(map, member.def, member.Position, CellRect.WholeMap(map));
    }

    internal void DrawWallFootBatch(ULS_GroupDrawContext context, CellRect viewRect)
    {
        if (!presenter.states.TryGetValue(context.run, out ULS_IsoRimRunState state))
        {
            return;
        }

        int level = IsoRimMod.Settings.groundShadows ? WallFootLevel(context.platformWellDepth) : 0;
        bool on = level > 0;
        ulong key = (14695981039346656037UL ^ (on ? 2UL : 1UL)) * 1099511628211UL;
        if (on)
        {
            foreach (Building_LiftController member in context.members)
            {
                int flags = WallShadeFlags(context.map, member);
                key = (key ^ (ulong)(uint)context.map.cellIndices.CellToIndex(member.Position)) * 1099511628211UL;
                key = (key ^ (ulong)(uint)flags) * 1099511628211UL;
            }
        }

        if (key != state.wallShadeKey)
        {
            DisposeWallShade(state);
            if (on)
            {
                state.wallShade = BuildWallFoot(context, raised: false);
                state.wallShadeRaised = BuildWallFoot(context, raised: true);
            }

            state.wallShadeKey = key;
        }

        if (!state.memberRect.Overlaps(viewRect))
        {
            return;
        }

        Material material = ShadeMaterial(level);
        Matrix4x4 matrix = Matrix4x4.Translate(context.motion.offset + new Vector3(0f,
            ULS_ControllerFrame.ShaftBandAltitude + ULS_LiftClipRenderer.LiftPlatformLift, 0f));
        if (state.wallShade != null)
        {
            using (new ULS_IsoRimLiftScope(state.platformTop))
            {
                ULS_IsoRimLiftBake.DrawPart(state.wallShade, matrix, material);
            }
        }

        if (state.wallShadeRaised != null)
        {
            using (new ULS_IsoRimLiftScope(Bridges.Deck + state.platformTop))
            {
                ULS_IsoRimLiftBake.DrawPart(state.wallShadeRaised, matrix, material);
            }
        }
    }

    private int WallShadeFlags(Map map, Building_LiftController member)
    {
        if (!PlatformPlateDrawable(map, member))
        {
            return 0;
        }

        return 1 | (presenter.RaisedDeck.IsRaised(map, member.Position) ? 2 : 0) |
               ULS_TransitCoverDraw.WallShadeMask(map, member, member.Position) << 2;
    }

    private static int WallFootLevel(float platformWellDepth)
    {
        return ShadeLevel(platformWellDepth / WallFootFullDepth);
    }

    internal static int ShadeLevel(float strength01)
    {
        return (int)MathF.Round(Math.Clamp(strength01, 0f, 1f) * WallFootLevels);
    }

    internal static Material ShadeMaterial(int level)
    {
        Material source = R3DMaterials.GroundShadow;
        if (level >= WallFootLevels)
        {
            return source;
        }

        if (wallFootMaterials[level] == null)
        {
            var material = new Material(source)
            {
                name = source.name + "_ULSWallFoot" + level,
                renderQueue = source.renderQueue
            };
            material.SetColor("_Color", new Color(1f, 1f, 1f, (float)level / WallFootLevels));
            wallFootMaterials[level] = material;
        }

        return wallFootMaterials[level];
    }

    private Mesh BuildWallFoot(ULS_GroupDrawContext context, bool raised)
    {
        List<Vector3> positions = new List<Vector3>();
        List<Color32> colors = new List<Color32>();
        List<int> triangles = new List<int>();
        var dark = new Color32(0, 0, 0, (byte)(WallFootDark * 255f));
        var clear = new Color32(0, 0, 0, 0);
        foreach (Building_LiftController member in context.members)
        {
            int flags = WallShadeFlags(context.map, member);
            if ((flags & 1) == 0 || (flags & 2) != 0 != raised)
            {
                continue;
            }

            int walls = (flags >> 2) & 0xF;
            Vector3 centre = member.Position.ToVector3Shifted();
            centre.y = WallFootLift;
            for (int i = 0; i < 4; i++)
            {
                if ((walls & (1 << i)) == 0)
                {
                    continue;
                }

                Vector3 d = GenAdj.CardinalDirections[i].ToVector3();
                var p = new Vector3(d.z, 0f, -d.x);
                Vector3 a = centre + d * 0.5f + p * 0.5f;
                Vector3 b = a - p;
                int start = positions.Count;
                positions.Add(a);
                positions.Add(a - d * WallFootReach);
                positions.Add(b - d * WallFootReach);
                positions.Add(b);
                colors.Add(dark);
                colors.Add(clear);
                colors.Add(clear);
                colors.Add(dark);
                triangles.Add(start);
                triangles.Add(start + 1);
                triangles.Add(start + 2);
                triangles.Add(start);
                triangles.Add(start + 2);
                triangles.Add(start + 3);
            }
        }

        if (positions.Count == 0)
        {
            return null;
        }

        Mesh mesh = ULS_EngineMeshWriter.NewMesh("uls_lift_platform_wall_foot_batch");
        ULS_EngineMeshWriter.Write(mesh, positions, triangles, colors: colors);
        return mesh;
    }

    internal static void DisposeWallShade(ULS_IsoRimRunState state)
    {
        state.wallShade?.Dispose();
        state.wallShadeRaised?.Dispose();
        state.wallShade = null;
        state.wallShadeRaised = null;
        state.wallShadeKey = 0UL;
    }
}
