using System;
using System.Collections.Generic;
using HarmonyLib;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimShipFlightCapture
{
    internal const string CopyMeshName = "uls_iso_ship_capture_copy";

    private static readonly AccessTools.FieldRef<List<ShipCapture.Rec>> ShellRecording =
        ULS_VisualBinding.StaticFieldRef<List<ShipCapture.Rec>>(typeof(Shell), "Recording",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_ShipCaptureMissing",
                ULS_IsoRimLocate.Member("Shell.Recording")));

    private static readonly AccessTools.FieldRef<bool> Storing =
        ULS_VisualBinding.StaticFieldRef<bool>(typeof(ShipCapture), "storing",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_ShipCaptureMissing",
                ULS_IsoRimLocate.Member("ShipCapture.storing")));

    private static readonly Dictionary<Mesh, Vector3> anchors = new();

    private static readonly Dictionary<Mesh, Mesh> copies = new();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> positions = new();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> normals = new();

    [ULS_ScratchBuffer]
    private static readonly List<Vector4> tangents = new();

    [ULS_ScratchBuffer]
    private static readonly List<Vector2> uv = new();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> uv2 = new();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> colors = new();

    [ULS_ScratchBuffer]
    private static readonly List<int> triangles = new();

    internal static bool Note(Mesh mesh, Matrix4x4 matrix, Material material)
    {
        if (ShellRecording == null || Storing == null || !ShipCapture.Recording || ShellRecording() != null)
        {
            return false;
        }

        Vector3 anchor = AnchorOf(mesh);
        Matrix4x4 rebased = matrix * Matrix4x4.Translate(anchor);
        return ShipCapture.Note(Storing() ? CopyOf(mesh, anchor) : mesh, rebased, material, null);
    }

    internal static void Release()
    {
        foreach (Mesh copy in copies.Values)
        {
            copy.Dispose();
        }

        copies.Clear();
        anchors.Clear();
    }

    private static Vector3 AnchorOf(Mesh mesh)
    {
        if (anchors.TryGetValue(mesh, out Vector3 anchor))
        {
            return anchor;
        }

        ULS_EngineMeshReader.Positions(mesh, positions);
        if (positions.Count > 0)
        {
            float minX = float.PositiveInfinity, minZ = float.PositiveInfinity;
            float maxX = float.NegativeInfinity, maxZ = float.NegativeInfinity;
            foreach (Vector3 p in positions)
            {
                minX = Math.Min(minX, p.x);
                minZ = Math.Min(minZ, p.z);
                maxX = Math.Max(maxX, p.x);
                maxZ = Math.Max(maxZ, p.z);
            }

            anchor = new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f);
        }

        positions.Clear();
        anchors[mesh] = anchor;
        return anchor;
    }

    private static Mesh CopyOf(Mesh mesh, Vector3 anchor)
    {
        if (copies.TryGetValue(mesh, out Mesh copy))
        {
            return copy;
        }

        ULS_EngineMeshReader.Positions(mesh, positions);
        ULS_EngineMeshReader.Normals(mesh, normals);
        ULS_EngineMeshReader.Tangents(mesh, tangents);
        ULS_EngineMeshReader.Uv0(mesh, uv);
        ULS_EngineMeshReader.Uv1(mesh, uv2);
        ULS_EngineMeshReader.Colors(mesh, colors);
        ULS_EngineMeshReader.Triangles(mesh, triangles);
        for (int i = 0; i < positions.Count; i++)
        {
            positions[i] -= anchor;
        }

        copy = ULS_EngineMeshWriter.NewMesh(CopyMeshName);
        ULS_EngineMeshWriter.Write(copy, positions, triangles, normals, tangents: tangents, colors: colors, uv: uv,
            uv2: uv2);
        positions.Clear();
        normals.Clear();
        tangents.Clear();
        uv.Clear();
        uv2.Clear();
        colors.Clear();
        triangles.Clear();
        copies[mesh] = copy;
        return copy;
    }
}
