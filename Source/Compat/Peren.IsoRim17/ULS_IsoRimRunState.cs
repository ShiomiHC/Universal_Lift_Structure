using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimRunState
{
    internal ULS_GroupSinkCurve curve = ULS_GroupSinkCurve.Undetermined;
    internal float dmax;
    internal int screenShadowBand = int.MinValue;

    internal readonly Dictionary<Thing, float> heights = new();

    internal readonly Dictionary<Thing, ULS_IsoRimLiftBake.Baked> bakes = new();

    internal readonly Dictionary<Thing, bool> bakedLit = new();

    internal readonly Dictionary<Thing, float> liveBases = new();

    internal readonly Dictionary<Thing, ULS_IsoRimLiftBake.Baked> riderBakes = new();

    internal readonly List<(Mesh mesh, Material material)> pillarSinking = new();
    internal readonly List<(Mesh mesh, Material material)> pillarFixed = new();
    internal CellRect pillarRect;
    internal ulong pillarKey;

    internal readonly List<Vector3> glowVerts = new();
    internal readonly List<Color32> glowColors = new();
    internal readonly List<int> glowTris = new();
    internal Mesh glowMesh;
    internal float glowCut = float.NaN;
    internal bool glowHasTris;

    internal CellRect memberRect;

    internal readonly List<(Mesh mesh, Material material)> platformModel = new();
    internal ulong platformModelKey;

    internal readonly List<(Mesh mesh, Material material)> platformMarks = new();
    internal float platformTop;
    internal float trayRise;

    internal readonly List<(Mesh mesh, Material material)> blockBatch = new();
    internal readonly List<(Mesh mesh, Material material)> modelBatch = new();
    internal readonly List<(Mesh mesh, Material material)> modelBatchRaised = new();
    internal ulong batchKey;

    internal Mesh wallShade;
    internal Mesh wallShadeRaised;
    internal ulong wallShadeKey;

    internal readonly List<(float height, Mesh mesh)> rimShade = new();
    internal ulong rimShadeKey;

    internal readonly Dictionary<IntVec3, ULS_IsoRimLiftBake.Baked> coverPlates = new();
    internal readonly Dictionary<IntVec3, ULS_IsoRimLiftBake.Baked> coverRibs = new();
    internal readonly List<LayerSubMesh> coverOut = new();
    internal ulong coverKey;
    internal float coverSlide = float.NaN;
}
