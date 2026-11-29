using System;
using System.Collections.Generic;
using System.IO;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimRuinModel
{
    private const string Folder = "1.7/Mods/Peren.IsoRim17/Models/controller_ruin/";

    private const int SaltRim = 10;
    private const int SaltFloor = 20;
    private const int SaltDebris = 30;
    private const int SaltSeam = 40;
    private const int SaltJunction = 50;

    private static readonly Vector3 JunctionShift = new(0.5f, 0f, -0.5f);

    private static readonly float[] CornerTurn = { 0f, 90f, 180f, 270f };

    private static readonly (float turn, Vector3 shift)[] EdgePlace =
    {
        (0f, Vector3.zero), (90f, new Vector3(0f, 0f, 0.5f)),
        (180f, new Vector3(0.5f, 0f, 0f)), (90f, Vector3.zero),
        (180f, Vector3.zero), (270f, new Vector3(0f, 0f, -0.5f)),
        (0f, new Vector3(-0.5f, 0f, 0f)), (270f, Vector3.zero),
    };

    private static bool attempted;
    private static bool loaded;

    [ULS_ScratchBuffer]
    private static readonly List<string> unreadable = new List<string>();

    private static Part[] rimOuter;
    private static Part[] rimEdge;
    private static Part[] rimInner;
    private static Part[] floors;
    private static Part[] debris;
    private static Part[] seams;
    private static Part[] junctions;

    internal sealed record Part(string Name, Model Model);

    internal readonly record struct Placement(string Name, Model Model, float Angle, Vector3 Shift);

    internal static string FolderForProbe = null;

    internal static bool Available => EnsureLoaded();

    internal static bool Loaded => loaded;

    internal static bool Ready => UnityData.IsInMainThread ? Available : Loaded;

    internal static IEnumerable<Part> Parts
    {
        get
        {
            foreach (Part[] family in new[] { rimOuter, rimEdge, rimInner, floors, debris, seams, junctions })
            {
                foreach (Part part in family)
                {
                    yield return part;
                }
            }
        }
    }

    internal static void Select(Map map, IntVec3 cell, Func<Map, IntVec3, bool> isPit, List<Placement> into)
    {
        into.Add(Pick(floors, cell, SaltFloor, Turn(cell, SaltFloor + 1), Vector3.zero));
        into.Add(Pick(debris, cell, SaltDebris, Turn(cell, SaltDebris + 1), Vector3.zero));
        for (int q = 0; q < 4; q++)
        {
            int state = ULS_RuinPrint.QuadState(map, cell, q, isPit);
            switch (state)
            {
                case 0:
                    into.Add(Pick(rimOuter, cell, SaltRim + q, CornerTurn[q], Vector3.zero));
                    break;
                case 1:
                case 2:
                    (float turn, Vector3 shift) = EdgePlace[q * 2 + state - 1];
                    into.Add(Pick(rimEdge, cell, SaltRim + q, turn, shift));
                    break;
                case 3:
                    into.Add(Pick(rimInner, cell, SaltRim + q, CornerTurn[q], Vector3.zero));
                    break;
            }
        }

        if (isPit(map, cell + IntVec3.East))
        {
            into.Add(Pick(seams, cell, SaltSeam, 0f, Vector3.zero));
        }

        if (isPit(map, cell + IntVec3.South))
        {
            into.Add(Pick(seams, cell, SaltSeam + 1, 90f, Vector3.zero));
        }

        if (isPit(map, cell + IntVec3.East) && isPit(map, cell + IntVec3.South) &&
            isPit(map, cell + IntVec3.SouthEast))
        {
            into.Add(Pick(junctions, cell, SaltJunction, Turn(cell, SaltJunction + 1), JunctionShift));
        }
    }

    internal static void PrintCell(SectionLayer layer, Map map, IntVec3 cell, Func<Map, IntVec3, bool> isPit,
        List<Placement> scratch)
    {
        WriteCell(layer, map, cell, isPit, scratch, out _, out _, out _);
    }

    internal static void PrintCellMark(SectionLayer layer, Map map, IntVec3 cell, Func<Map, IntVec3, bool> isPit,
        List<Placement> scratch)
    {
        LayerSubMesh basePass = WriteCell(layer, map, cell, isPit, scratch, out Material lit, out int startVerts,
            out int startTris);
        ULS_IsoRimShaft.MoveToLitMark(layer, basePass, lit, startVerts, startTris);
    }

    private static LayerSubMesh WriteCell(SectionLayer layer, Map map, IntVec3 cell, Func<Map, IntVec3, bool> isPit,
        List<Placement> scratch, out Material lit, out int startVerts, out int startTris)
    {
        Building_ULS_ControllerRuin owner = ULS_RuinPrint.OwnerAt(map, cell);
        lit = R3DMaterials.Lit(0);
        LayerSubMesh basePass = MeshWriter.Sub(layer, lit);
        startVerts = basePass.verts.Count;
        startTris = basePass.tris.Count;
        Vector3 center = ULS_IsoRimControllerModel.Center(cell);
        Select(map, cell, isPit, scratch);
        foreach (Placement placement in scratch)
        {
            int before = basePass.verts.Count;
            if (!ModelBaker.WritePart(layer, owner, placement.Model, center + placement.Shift,
                    Quaternion.AngleAxis(placement.Angle, Vector3.up), Vector3.zero, -ULS_IsoRimRuinPits.Depth,
                    Color.white, 0f) ||
                basePass.verts.Count - before != placement.Model.positions.Length)
            {
                throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_IsoRim_RuinPartWriteIncomplete",
                    placement.Name));
            }
        }

        scratch.Clear();
        return basePass;
    }

    private static Placement Pick(Part[] family, IntVec3 cell, int salt, float angle, Vector3 shift)
    {
        Part part = family[ULS_RuinPrint.Hash(cell, salt) % (uint)family.Length];
        return new Placement(part.Name, part.Model, angle, shift);
    }

    private static float Turn(IntVec3 cell, int salt)
    {
        return (4u - ULS_RuinPrint.Hash(cell, salt) % 4u) % 4u * 90f;
    }

    private static bool EnsureLoaded()
    {
        if (attempted)
        {
            return loaded;
        }

        attempted = true;
        loaded = false;
        unreadable.Clear();
        string root = LoadedModManager.GetMod<UniversalLiftStructureMod>().Content.RootDir;
        rimOuter = LoadFamily(root, "rim_outer");
        rimEdge = LoadFamily(root, "rim_edge");
        rimInner = LoadFamily(root, "rim_inner");
        floors = LoadFamily(root, "floor");
        debris = LoadFamily(root, "debris");
        seams = LoadFamily(root, "seam");
        junctions = LoadFamily(root, "junction");
        if (unreadable.Count > 0)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_RuinModelUnusable", FolderForProbe ?? Folder, string.Join(", ", unreadable));
            return false;
        }

        loaded = true;
        return true;
    }

    private static Part[] LoadFamily(string root, string family)
    {
        List<Part> parts = new();
        for (char letter = 'a'; letter <= 'z'; letter++)
        {
            string name = "ruin_" + family + "_" + letter;
            string path = PathOf(root, name);
            if (letter > 'a' && !File.Exists(path))
            {
                break;
            }

            Model model = ModelLibrary.LoadFile(path);
            if (model == null)
            {
                unreadable.Add(name);
                return null;
            }

            parts.Add(new Part(name, model));
        }

        return parts.ToArray();
    }

    private static string PathOf(string root, string name)
    {
        return Path.GetFullPath(Path.Combine(root, (FolderForProbe ?? Folder) + name + ".obj"));
    }
}
