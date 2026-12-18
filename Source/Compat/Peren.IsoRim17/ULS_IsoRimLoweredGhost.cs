using System;
using System.Collections.Generic;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimLoweredGhost
{
    private const float OpenInset = 0.02f;
    private const float SideShade = 0.78f;

    private static readonly IntVec3[] Side = { IntVec3.South, IntVec3.East, IntVec3.North, IntVec3.West };

    private readonly Dictionary<(int mask, float height), Mesh> boxCache = new();

    private readonly Dictionary<(int mask, float height), Mesh> frameBoxCache = new();

    private readonly List<ULS_IsoRimLiftBake.Placement> doorPlacements = new();
    private readonly List<ULS_IsoRimLiftBake.StagedThing> doorStaged = new();

    private readonly Dictionary<IntVec3, int> maskByCell = new();
    private int maskEpoch = -1;
    private int maskMapId = -1;

    private readonly ULS_IsoRimGhostBake bake;

    internal ULS_IsoRimLoweredGhost(ULS_IsoRimGhostBake bake)
    {
        this.bake = bake;
    }

    internal static bool GhostsReady =>
        !Ghosts.FixOff && View3D.Ready && IsoRimMod.Settings.ghosts3D && R3DMaterials.Ghost != null;

    internal bool CachesEmpty => boxCache.Count == 0 && frameBoxCache.Count == 0 && maskByCell.Count == 0;

    internal void ClearCaches()
    {
        foreach (Mesh mesh in boxCache.Values)
        {
            mesh.Dispose();
        }

        boxCache.Clear();
        foreach (Mesh mesh in frameBoxCache.Values)
        {
            mesh.Dispose();
        }

        frameBoxCache.Clear();
        maskByCell.Clear();
        maskEpoch = -1;
    }

    internal bool TryDraw(Building_LiftController controller, Building lowered, IntVec3 cell, Rot4 rot)
    {
        if (!GhostsReady)
        {
            return false;
        }

        switch (lowered)
        {
            case Building_Door door:
                return TryDrawDoor(controller, door, cell, rot);
            case Frame frame:
                return TryDrawFrame(controller, frame, cell, rot, content: false, default);
        }

        ThingForm form = Forms.For(lowered.def);
        switch (form.form)
        {
            case Form3D.Model when form.model is { HasModel: true } && form.model.def.shape != ModelShape.Tube:
                if (!bake.TryDraw(controller, lowered, cell, rot, default, ULS_IsoRimGhostBake.Kind.Model,
                        out float modelTop))
                {
                    return false;
                }

                if (lowered is Building_TurretGun && !ULS_IsoRimTurretTop.HasTopModel(lowered))
                {
                    ULS_GhostRenderer.DrawLoweredTurretTopGhost(lowered, cell, rot, ExtrudedTopLift(modelTop));
                }

                return true;
            case Form3D.Block:
                DrawBlock(controller.Map, lowered, cell, rot, form.height);
                return true;
            case Form3D.Extruded when form.height > 0.004f && lowered.def.graphic is not Graphic_Linked:
                if (!bake.TryDraw(controller, lowered, cell, rot, default, ULS_IsoRimGhostBake.Kind.Recolor,
                        out float top))
                {
                    return false;
                }

                ULS_GhostRenderer.DrawLoweredBuildingGhost(controller, lowered, cell, rot, ExtrudedTopLift(top));
                return true;
            case Form3D.Ground:
                return bake.TryDraw(controller, lowered, cell, rot, default, ULS_IsoRimGhostBake.Kind.Ground, out _);
            default:
                return false;
        }
    }

    private bool TryDrawDoor(Building_LiftController controller, Building_Door door, IntVec3 cell, Rot4 rot)
    {
        Map map = controller.Map;
        if (map == null || !ULS_IsoRimRuinPits.DoorShows3D(door.def) || !ULS_IsoRimLiftBake.CanStage() ||
            !ULS_IsoRimDoorOverhang.CanGhost)
        {
            return false;
        }

        doorPlacements.Add(new ULS_IsoRimLiftBake.Placement(door, cell, rot));
        foreach (IntVec3 side in GenAdj.CellsAdjacentCardinal(cell, rot, door.def.Size))
        {
            if (side.InBounds(map) &&
                ULS_IsoRimGhostBake.TryCoveringLowered(map, side, out ULS_IsoRimGhostBake.Covering neighbor) &&
                neighbor.thing != door)
            {
                doorPlacements.Add(new ULS_IsoRimLiftBake.Placement(neighbor.thing, neighbor.anchor, neighbor.rot));
            }
        }

        try
        {
            ULS_IsoRimLiftBake.Stage(map, doorPlacements, doorStaged);
            doorPlacements.Clear();
            return ULS_IsoRimDoorOverhang.DrawGhost(door, PreviewColor(ULS_GhostRenderer.LoweredGhostColor));
        }
        finally
        {
            ULS_IsoRimLiftBake.Unstage(map, doorStaged);
        }
    }

    internal bool TryDrawFrame(Building_LiftController controller, Frame frame, IntVec3 cell, Rot4 rot, bool content,
        in ULS_ContentDrawPose pose)
    {
        ThingForm built = Forms.For(frame.BuildDef);
        if (built.form == Form3D.Model && built.model is { HasModel: true } && built.model.def.shape != ModelShape.Tube)
        {
            if (!bake.TryDraw(controller, frame, cell, rot, pose, ULS_IsoRimGhostBake.Kind.FrameModel, out _))
            {
                return false;
            }
        }
        else if (built.form == Form3D.Block)
        {
            DrawBoxes(frame, cell, rot, built.height, 0f, frame: true);
        }
        else
        {
            return false;
        }

        if (content)
        {
            ULS_GhostRenderer.DrawLoweredContentGhost(frame, cell, rot, pose);
        }
        else
        {
            ULS_GhostRenderer.DrawLoweredFrameLookGhost(frame, cell, rot);
        }

        return true;
    }

    internal void DrawBoxes(Thing thing, IntVec3 rootCell, Rot4 rot, float height, float baseHeight, bool frame)
    {
        Mesh box = BoxFor(0, height, frame);
        Matrix4x4 squash = Matrix4x4.Scale(new Vector3(1f, 1f / View3D.Squash, 1f));
        foreach (IntVec3 c in GenAdj.OccupiedRect(rootCell, rot, thing.def.Size))
        {
            ULS_MeshDraw.Draw(box, Matrix4x4.Translate(new Vector3(c.x, baseHeight / View3D.Squash, c.z)) * squash,
                R3DMaterials.Ghost, ULS_ClipBuffer.None);
        }
    }

    private void DrawBlock(Map map, Building lowered, IntVec3 cell, Rot4 rot, float height)
    {
        int contentRevision = map.GetComponent<ULS_ControllerGroupMapComponent>().loweredContentRevision;
        if (maskEpoch != contentRevision || maskMapId != map.uniqueID)
        {
            maskByCell.Clear();
            maskEpoch = contentRevision;
            maskMapId = map.uniqueID;
        }

        Matrix4x4 squash = Matrix4x4.Scale(new Vector3(1f, 1f / View3D.Squash, 1f));
        foreach (IntVec3 boxCell in GenAdj.OccupiedRect(cell, rot, lowered.def.Size))
        {
            if (!maskByCell.TryGetValue(boxCell, out int mask))
            {
                for (int k = 0; k < 4; k++)
                {
                    if (LoweredBoxAt(map, boxCell + Side[k], height))
                    {
                        mask |= 1 << k;
                    }
                }

                maskByCell[boxCell] = mask;
            }

            ULS_MeshDraw.Draw(BoxFor(mask, height, frame: false),
                Matrix4x4.Translate(new Vector3(boxCell.x, 0f, boxCell.z)) * squash, R3DMaterials.Ghost, ULS_ClipBuffer.None);
        }
    }

    private static bool LoweredBoxAt(Map map, IntVec3 cell, float height)
    {
        if (map == null || !cell.InBounds(map) ||
            !ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) ||
            controller.CoveringLoweredEdifice is not { } lowered)
        {
            return false;
        }

        ThingForm form = Forms.For(lowered.def);
        return form.form == Form3D.Block && form.height >= height - 0.01f;
    }

    private Mesh BoxFor(int mask, float height, bool frame)
    {
        Dictionary<(int mask, float height), Mesh> cache = frame ? frameBoxCache : boxCache;
        (int, float) key = (mask, height);
        if (cache.TryGetValue(key, out Mesh mesh))
        {
            return mesh;
        }

        bool south = (mask & 1) != 0;
        bool east = (mask & 2) != 0;
        bool north = (mask & 4) != 0;
        bool west = (mask & 8) != 0;
        float y = height;
        float x0 = west ? 0f : OpenInset;
        float z0 = south ? 0f : OpenInset;
        float x1 = east ? 1f : 1f - OpenInset;
        float z1 = north ? 1f : 1f - OpenInset;
        Color col = frame ? FrameGhost3DColor : PreviewColor(ULS_GhostRenderer.LoweredGhostColor);
        Color32 top = col;
        Color32 side = new Color(col.r * SideShade, col.g * SideShade, col.b * SideShade, col.a);

        List<Vector3> verts = new List<Vector3>();
        List<Color32> colors = new List<Color32>();
        List<int> tris = new List<int>();
        AddQuad(verts, colors, tris, top, new(x0, y, z0), new(x0, y, z1), new(x1, y, z1), new(x1, y, z0));
        if (!south)
        {
            AddQuad(verts, colors, tris, side, new(x0, 0f, z0), new(x0, y, z0), new(x1, y, z0), new(x1, 0f, z0));
        }

        if (!north)
        {
            AddQuad(verts, colors, tris, side, new(x1, 0f, z1), new(x1, y, z1), new(x0, y, z1), new(x0, 0f, z1));
        }

        if (!west)
        {
            AddQuad(verts, colors, tris, side, new(x0, 0f, z1), new(x0, y, z1), new(x0, y, z0), new(x0, 0f, z0));
        }

        if (!east)
        {
            AddQuad(verts, colors, tris, side, new(x1, 0f, z0), new(x1, y, z0), new(x1, y, z1), new(x1, 0f, z1));
        }

        mesh = ULS_EngineMeshWriter.NewMesh("ULS_IsoRimLoweredGhost");
        ULS_EngineMeshWriter.Write(mesh, verts, tris, colors: colors);
        cache[key] = mesh;
        return mesh;
    }

    internal static Matrix4x4 ExtrudedTopLift(float top)
    {
        return View3D.LiftMatrix(top + 0.01f) * Matrix4x4.Scale(new Vector3(1f, 0f, 1f));
    }

    internal static Color FrameGhost3DColor
    {
        get
        {
            Color preview = PreviewColor(ULS_GhostRenderer.LoweredGhostColor);
            return new Color(preview.r, preview.g, preview.b, 0.17f);
        }
    }

    internal static Color PreviewColor(Color tint)
    {
        return new Color(float.Lerp(tint.r, 0.6f, 0.25f), float.Lerp(tint.g, 0.8f, 0.25f), float.Lerp(tint.b, 1f, 0.25f),
            0.45f);
    }

    private static void AddQuad(List<Vector3> verts, List<Color32> colors, List<int> tris, Color32 color,
        Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int start = verts.Count;
        verts.Add(a);
        verts.Add(b);
        verts.Add(c);
        verts.Add(d);
        for (int i = 0; i < 4; i++)
        {
            colors.Add(color);
        }

        tris.Add(start);
        tris.Add(start + 1);
        tris.Add(start + 2);
        tris.Add(start);
        tris.Add(start + 2);
        tris.Add(start + 3);
    }
}
