using System;
using System.Collections.Generic;
using System.IO;
using IsoRim;
using UnityEngine;
using Verse;
using EdgeKind = Universal_Lift_Structure.ULS_ControllerFrame.EdgeKind;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[StaticConstructorOnStartup]
internal static class ULS_IsoRimControllerModel
{
    private const string Folder = "1.7/Mods/Peren.IsoRim17/Models/lift_controller/";

    private const float OutlineMinSize = 2f;

    private static readonly string[] FrameInnerMaterials = { "uls_frame_inner", "uls_frame_auto_inner" };

    private static readonly Color BandOff = new Color(70f / 255f, 72f / 255f, 74f / 255f);

    private const string LampMaterial = "uls_panel_lamp";
    private static readonly Color LampIdleManual = new Color(160f / 255f, 160f / 255f, 155f / 255f);

    private const string GlowShader = "IsoRimBlend";
    private const int GlowQueue = 3101;
    private const string GlowCoreMaterial = "uls_lamp_glow";
    private const string BandGlowCoreMaterial = "uls_band_glow";

    private const float BandGlowCoreLift = 40f / 255f;

    private const float BandHaloAlpha = 100f / 255f;
    private const float BandNear = 7f / 256f;
    private const float BandFar = 11f / 256f;

    private const float HaloAlpha = 245f / 255f;

    private static readonly string[] EndNames = { "miter", "flat", "concave", "notch", "vconcave" };

    private static bool attempted;
    private static bool loaded;

    [ULS_ScratchBuffer]
    private static readonly List<string> unreadable = new List<string>();

    private static Model platform;
    private static Model shoe;
    private static Model seam;
    private static Model seamAuto;
    private static Model seamCorner;
    private static Model seamCornerAuto;
    private static Model cover;
    private static Model well;
    private static Model wellOpenBack;
    private static Model wellSlotCover;
    private static Model wellSlotRib;
    private static Model rib;
    private static Model panel;
    private static Model panelIdleManual;
    private static Model panelSocket;
    private static Model panelGlow;
    private static Color32[] panelGlowColors;
    private static Material glowMaterial;

    private static Color32[][] panelGlowColorsAuto = Array.Empty<Color32[]>();

    private static readonly Model[] frames = new Model[25];
    private static readonly Model[] framesAuto = new Model[25];
    private static readonly Model[] shells = new Model[25];
    private static readonly Model[] shellsAuto = new Model[25];
    private static readonly Model[] bandGlows = new Model[25];

    private static readonly Model[] bandCores = new Model[25];

    private static Color32[][][] bandGlowColors = Array.Empty<Color32[][]>();
    private static Color32[][][] bandIdleColors = Array.Empty<Color32[][]>();

    internal static bool Available => EnsureLoaded();

    internal static bool Loaded => loaded;

    internal static Model Platform => platform;
    internal static Model Well => well;
    internal static Model WellOpenBack => wellOpenBack;
    internal static Model Cover => cover;

    internal enum WellSlot : byte
    {
        None,
        Cover,
        Rib
    }

    internal static Model WellModel(bool openBack, WellSlot slot)
    {
        if (openBack)
        {
            return wellOpenBack;
        }

        return slot switch
        {
            WellSlot.Cover => wellSlotCover,
            WellSlot.Rib => wellSlotRib,
            _ => well
        };
    }

    internal static Material GlowMaterial => glowMaterial;

    internal static float PartsTop
    {
        get
        {
            float top = Math.Max(cover.maxY, Math.Max(panel.maxY, panelGlow.maxY));
            for (int i = 0; i < frames.Length; i++)
            {
                top = Math.Max(top, Math.Max(frames[i].maxY, Math.Max(framesAuto[i].maxY, bandGlows[i].maxY)));
            }

            return top;
        }
    }

    internal static bool Applies(Building_LiftController controller, bool shaftOpen)
    {
        if (!ULS_IsoRimTakeover.StaticModelView)
        {
            return false;
        }

        if (shaftOpen)
        {
            ULS_GroupLiftRun run = controller.AttachedLiftRun;
            if (run == null || !ULS_IsoRimLiftPresenter.Instance.Accepts(run))
            {
                return false;
            }
        }

        return Available;
    }

    internal static ControllerModelTops Tops(bool covered)
    {
        float squash = View3D.Squash;
        PartTops tops = IsoRimMod.Settings.texturedModels ? texturedTops : plainTops;
        return new ControllerModelTops((covered ? tops.cover : tops.platform) / squash, tops.frame / squash,
            tops.panel / squash);
    }

    private readonly record struct PartTops(float platform, float cover, float frame, float panel);

    private static PartTops plainTops;
    private static PartTops texturedTops;

    private static PartTops MeasureTops(bool textured)
    {
        float frameTop = 0f;
        for (int i = 0; i < frames.Length; i++)
        {
            frameTop = Math.Max(frameTop, Math.Max(Top(frames[i], textured), Top(framesAuto[i], textured)));
        }

        return new PartTops(Top(platform, textured), Top(cover, textured), frameTop, Top(panel, textured));
    }

    private static float Top(Model model, bool textured)
    {
        float top = model.maxY;
        if (!textured || model.materials == null || model.uvs == null || model.material == null)
        {
            return top;
        }

        for (int j = 0; j + 2 < model.positions.Length; j += 3)
        {
            if (model.materials[model.material[j]]?.texture == null)
            {
                continue;
            }

            float lift = model.normals[j].y * ModelBaker.FaceLift;
            for (int k = j; k < j + 3; k++)
            {
                top = Math.Max(top, model.positions[k].y + lift);
            }
        }

        return top;
    }

    internal static void PrintCell(SectionLayer layer, Building_LiftController controller, IntVec3 cell,
        in ULS_ControllerFrame.CellPrint print, Func<IntVec3, bool> sameLevel, Func<IntVec3, bool> deckNeighbor)
    {
        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<ULS_ControllerFrame.CornerKind> corners = stackalloc ULS_ControllerFrame.CornerKind[4];
        print.edges.CopyTo(edges);
        print.corners.CopyTo(corners);
        if (sameLevel != null)
        {
            SplitByLevel(cell, edges, corners, sameLevel);
        }
        else if (deckNeighbor != null)
        {
            TuckUnderDeck(cell, edges, deckNeighbor);
        }

        bool auto = ULS_ControllerFrame.HasAutoFrame(print.look);
        Model[] frameSet = auto ? framesAuto : frames;
        Model[] shellSet = auto ? shellsAuto : shells;
        Vector3 center = Center(cell);
        if (!print.shaftOpen)
        {
            int seamCorners = LevelSeamCorners(cell, ULS_ControllerFrame.SeamCornerMask(controller.Map, cell,
                controller.ControllerGroupId, print.edges, print.corners), edges, sameLevel, deckNeighbor);
            WriteCellParts(layer, controller, center, edges, seamCorners, print.covered, 0f, auto);
        }

        for (int side = 0; side < 4; side++)
        {
            if (edges[side] != EdgeKind.Exposed)
            {
                continue;
            }

            ULS_ControllerFrame.StripEnds(edges, corners, side, out int start, out int end);
            int strip = start * EndNames.Length + end;
            Write(layer, controller, frameSet[strip], center, side, outlineBold: 1f);
            if (sameLevel != null)
            {
                Write(layer, controller, shellSet[strip], center, side, outlineBold: 0f, baseHeight: -1f);
            }
        }

        if (print.panelSide >= 0)
        {
            bool switching = controller.Map.GetComponent<ULS_ControllerGroupMapComponent>().Intents
                .ShowTrayWarning(controller.ControllerGroupId);
            Model seat = print.lit && !switching ? panelSocket :
                print.usable && print.look != ULS_ControllerFrame.ControllerLook.Auto ? panelIdleManual : panel;
            Write(layer, controller, seat, center, print.panelSide, outlineBold: 0f);
        }
    }

    internal static void PrintCellGlow(SectionLayer layer, Building_LiftController controller, IntVec3 cell,
        in ULS_ControllerFrame.CellPrint print, Func<IntVec3, bool> sameLevel, Func<IntVec3, bool> deckNeighbor,
        bool buried)
    {
        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<ULS_ControllerFrame.CornerKind> corners = stackalloc ULS_ControllerFrame.CornerKind[4];
        print.edges.CopyTo(edges);
        print.corners.CopyTo(corners);
        if (sameLevel != null)
        {
            SplitByLevel(cell, edges, corners, sameLevel);
        }
        else if (deckNeighbor != null)
        {
            TuckUnderDeck(cell, edges, deckNeighbor);
        }

        bool band = print.look == ULS_ControllerFrame.ControllerLook.Auto;
        int slot = print.colorSlot;
        bool bandLit = band && print.usable && print.groupLit;
        bool bandIdle = band && print.usable && !print.groupLit;
        bool switching = print.usable && print.panelSide >= 0 && controller.Map
            .GetComponent<ULS_ControllerGroupMapComponent>().Intents.ShowTrayWarning(controller.ControllerGroupId);
        if (!bandLit && !bandIdle && !print.lit && !switching)
        {
            return;
        }

        if (band && print.usable)
        {
            EnsureGlowSlot(slot);
        }

        Vector3 center = Center(cell);
        Map map = controller.Map;
        ULS_ControllerCoverGlow.CellBury bury = buried ? ULS_ControllerCoverGlow.Sample(map, cell) : default;
        sampleBuried = bury.Any;
        if (sampleBuried)
        {
            ULS_ControllerCoverGlow.BeginSample(bury, ULS_ControllerCoverHeat.Resolve(map, controller, print.edges));
        }

        lightCount = 0;
        bool snowLight = bury.AnyScattering && print.groupLit;
        for (int side = 0; side < 4; side++)
        {
            if (edges[side] != EdgeKind.Exposed)
            {
                continue;
            }

            ULS_ControllerFrame.StripEnds(edges, corners, side, out int start, out int end);
            int strip = start * EndNames.Length + end;
            if (bandLit)
            {
                WriteGlow(layer, bandGlows[strip], bandGlowColors[slot][strip], center, side, glowUnder: true);
                if (snowLight)
                {
                    AddLight(bandGlows[strip], BandGlowCoreMaterial, side, ULS_ControllerCoverGlow.HaloPeak,
                        ULS_ControllerCoverGlow.HaloWidthMin, ULS_ControllerCoverGlow.HaloWidthMax);
                }
            }
            else if (bandIdle)
            {
                WriteGlow(layer, bandCores[strip], bandIdleColors[slot][strip], center, side, glowUnder: true);
            }
        }

        if (switching && lightCount > 0)
        {
            PrintSnowLight(layer, print, edges, corners, center, warning: false);
            lightCount = 0;
        }

        if (print.lit || switching)
        {
            WriteGlow(layer, panelGlow, band ? panelGlowColorsAuto[slot] : panelGlowColors, center,
                print.panelSide, glowUnder: false, warning: switching);
            if (bury.AnyScattering)
            {
                AddLight(panelGlow, GlowCoreMaterial, print.panelSide, ULS_ControllerCoverGlow.LampHaloPeak,
                    ULS_ControllerCoverGlow.LampHaloRadiusMin, ULS_ControllerCoverGlow.LampHaloRadiusMax);
            }
        }

        if (lightCount == 0)
        {
            return;
        }

        PrintSnowLight(layer, print, edges, corners, center, switching);
    }

    private static void PrintSnowLight(SectionLayer layer, in ULS_ControllerFrame.CellPrint print,
        ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<ULS_ControllerFrame.CornerKind> corners, Vector3 center, bool warning)
    {
        Material halo = ULS_ControllerCoverGlow.HaloMaterial(ULS_ControllerFrame.LitColor(print.look, print.colorSlot));
        LayerSubMesh lit = layer.GetSubMesh(warning ? SectionLayer_ULS_ControllerGlow.WarningLight(halo) : halo);
        Model[] frameSet = ULS_ControllerFrame.HasAutoFrame(print.look) ? framesAuto : frames;
        for (int side = 0; side < 4; side++)
        {
            if (edges[side] == EdgeKind.Exposed)
            {
                ULS_ControllerFrame.StripEnds(edges, corners, side, out int start, out int end);
                AppendSnowLight(lit, frameSet[start * EndNames.Length + end], center, side);
            }
        }

        if (print.panelSide >= 0)
        {
            AppendSnowLight(lit, panelSocket, center, print.panelSide);
        }
    }

    private const float SnowLightWidth = 0.5f;
    private const float SnowLightBoost = 1f / SnowLightWidth;

    private const float SnowLightShadowSoft = 0.03f;

    private const float SnowLightEdge = 1f / 32f;

    private const float SnowLightLift = ULS_ControllerFrame.StaticCoverStripLift + 0.002f;

    private static readonly (Vector3 a, Vector3 b, float peak, float widthMin, float widthMax)[] lights =
        new (Vector3, Vector3, float, float, float)[5];

    private static int lightCount;

    private static bool sampleBuried;

    private static void AddLight(Model model, string coreMaterial, int side, float peak, float widthMin,
        float widthMax)
    {
        float minX = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue, sumZ = 0f;
        int count = 0;
        for (int k = 0; k < model.positions.Length; k++)
        {
            if (!MaterialIs(model, k, coreMaterial))
            {
                continue;
            }

            Vector3 p = model.positions[k];
            minX = MathF.Min(minX, p.x);
            maxX = MathF.Max(maxX, p.x);
            maxY = MathF.Max(maxY, p.y);
            sumZ += p.z;
            count++;
        }

        Quaternion turn = Quaternion.AngleAxis(90f * side, Vector3.up);
        Vector3 a = turn * new Vector3(minX, 0f, sumZ / count);
        Vector3 b = turn * new Vector3(maxX, 0f, sumZ / count);
        a.y = b.y = maxY;
        lights[lightCount++] = (a, b, peak, widthMin, widthMax);
    }

    private static float SnowLightAt(Vector3 p)
    {
        float bury = ULS_ControllerCoverGlow.ScatterBuryAt(p.x + 0.5f, p.z + 0.5f);
        if (bury <= 0f)
        {
            return 0f;
        }

        float keep = 1f;
        for (int i = 0; i < lightCount; i++)
        {
            (Vector3 a, Vector3 b, float peak, float widthMin, float widthMax) = lights[i];
            Vector3 ab = b - a;
            float t = Math.Clamp(Vector3.Dot(p - a, ab) / Math.Max(ab.sqrMagnitude, 1e-6f), 0f, 1f);
            Vector3 nearest = a + ab * t;
            float width = float.Lerp(widthMin, widthMax, bury) * SnowLightWidth;
            float fall = Math.Max(0f, 1f - (p - nearest).magnitude / width);
            float shadow = Math.Clamp(1f - (nearest.y - p.y) / SnowLightShadowSoft, 0f, 1f);
            keep *= 1f - Math.Min(1f, peak * SnowLightBoost * bury * fall * fall * shadow);
        }

        return 1f - keep;
    }

    private static void AppendSnowLight(LayerSubMesh sub, Model model, Vector3 center, int side)
    {
        Quaternion turn = Quaternion.AngleAxis(90f * side, Vector3.up);
        float squash = View3D.Squash;
        float faceLift = IsoRimMod.Settings.texturedModels ? ModelBaker.FaceLift : 0f;
        for (int j = 0; j + 2 < model.positions.Length; j += 3)
        {
            if (model.normals[j].y < CoverFaceMinUp)
            {
                continue;
            }

            Vector3 out3 = turn * model.normals[j] * faceLift;
            Vector3 a = turn * model.positions[j] + out3;
            Vector3 ab = turn * model.positions[j + 1] + out3 - a;
            Vector3 ac = turn * model.positions[j + 2] + out3 - a;
            float edge = Math.Max(ab.magnitude, Math.Max(ac.magnitude, (ab - ac).magnitude));
            int n = Math.Max(1, (int)MathF.Ceiling(edge / SnowLightEdge));
            int first = sub.verts.Count;
            for (int r = 0; r <= n; r++)
            {
                for (int c = 0; c <= n - r; c++)
                {
                    Vector3 p = a + ab * (r / (float)n) + ac * (c / (float)n);
                    sub.verts.Add(new Vector3(center.x + p.x, SnowLightLift + p.y / squash, center.z + p.z));
                    sub.colors.Add(new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue,
                        (byte)Math.Clamp((int)MathF.Round(SnowLightAt(p) * 255f), 0, 255)));
                    sub.uvs.Add(default);
                }
            }

            int Index(int r, int c) => first + r * (n + 1) - r * (r - 1) / 2 + c;
            for (int r = 0; r < n; r++)
            {
                for (int c = 0; c < n - r; c++)
                {
                    sub.tris.Add(Index(r, c));
                    sub.tris.Add(Index(r + 1, c));
                    sub.tris.Add(Index(r, c + 1));
                    if (c + 1 < n - r)
                    {
                        sub.tris.Add(Index(r + 1, c));
                        sub.tris.Add(Index(r + 1, c + 1));
                        sub.tris.Add(Index(r, c + 1));
                    }
                }
            }
        }
    }

    private const float CoverFaceMinUp = 0.3f;

    internal static void AppendCoverStrips(in ULS_ControllerCoverMesh.Sink sink,
        in ULS_ControllerCoverMesh.CellInput input, Building_LiftController controller, IntVec3 cell,
        ReadOnlySpan<ULS_ControllerFrame.CornerKind> cornersIn, float lift, Func<IntVec3, bool> sameLevel,
        Func<IntVec3, bool> deckNeighbor)
    {
        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<ULS_ControllerFrame.CornerKind> corners = stackalloc ULS_ControllerFrame.CornerKind[4];
        input.edges.CopyTo(edges);
        cornersIn.CopyTo(corners);
        if (sameLevel != null)
        {
            SplitByLevel(cell, edges, corners, sameLevel);
        }
        else if (deckNeighbor != null)
        {
            TuckUnderDeck(cell, edges, deckNeighbor);
        }

        Map map = controller.Map;
        ULS_ControllerGroupMapComponent comp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        int groupId = controller.ControllerGroupId;
        bool auto = ULS_ControllerFrame.IsAutoLook(map, controller);
        Model[] frameSet = auto ? framesAuto : frames;
        Vector3 center = Center(cell);
        for (int side = 0; side < 4; side++)
        {
            if (edges[side] != EdgeKind.Exposed)
            {
                continue;
            }

            ULS_ControllerFrame.StripEnds(edges, corners, side, out int start, out int end);
            AppendCoverFaces(sink, input, frameSet[start * EndNames.Length + end], center, side, lift);
        }

        if (comp.TryGetPanelPlacement(groupId, out IntVec3 panelCell, out int panelSide) && panelCell == cell)
        {
            AppendCoverFaces(sink, input, panel, center, panelSide, lift);
        }
    }

    private static void AppendCoverFaces(in ULS_ControllerCoverMesh.Sink sink,
        in ULS_ControllerCoverMesh.CellInput input, Model model, Vector3 center, int side, float lift)
    {
        Quaternion turn = Quaternion.AngleAxis(90f * side, Vector3.up);
        float squash = View3D.Squash;
        float faceLift = IsoRimMod.Settings.texturedModels ? ModelBaker.FaceLift : 0f;
        Span<Vector3> corner = stackalloc Vector3[3];
        for (int j = 0; j + 2 < model.positions.Length; j += 3)
        {
            float up = model.normals[j].y;
            if (up < CoverFaceMinUp)
            {
                continue;
            }

            Vector3 out3 = turn * model.normals[j] * faceLift;
            for (int k = 0; k < 3; k++)
            {
                Vector3 p = turn * model.positions[j + k] + out3;
                corner[k] = new Vector3(center.x + p.x, lift + p.y / squash, center.z + p.z);
            }

            ULS_ControllerCoverMesh.AppendTriangle(sink, input, corner[0], corner[1], corner[2]);
        }
    }

    private static void SplitByLevel(IntVec3 cell, Span<EdgeKind> edges, Span<ULS_ControllerFrame.CornerKind> corners,
        Func<IntVec3, bool> sameLevel)
    {
        for (int i = 0; i < 4; i++)
        {
            IntVec3 neighbor = cell + GenAdj.CardinalDirections[i];
            if (edges[i] != EdgeKind.Exposed && !sameLevel(neighbor))
            {
                edges[i] = EdgeKind.Exposed;
            }

            if (corners[i] != ULS_ControllerFrame.CornerKind.Empty &&
                !sameLevel(neighbor + GenAdj.CardinalDirections[(i + 1) % 4]))
            {
                corners[i] = ULS_ControllerFrame.CornerKind.Empty;
            }
        }
    }

    private static int LevelSeamCorners(IntVec3 cell, int mask, ReadOnlySpan<EdgeKind> edges,
        Func<IntVec3, bool> sameLevel, Func<IntVec3, bool> deckNeighbor)
    {
        for (int c = 0; c < 4; c++)
        {
            int next = (c + 1) % 4;
            IntVec3 diagonal = cell + GenAdj.CardinalDirections[c] + GenAdj.CardinalDirections[next];
            bool level = sameLevel != null
                ? edges[c] == EdgeKind.Linked && edges[next] == EdgeKind.Linked && sameLevel(diagonal)
                : deckNeighbor == null || !deckNeighbor(diagonal);
            if (!level)
            {
                mask &= ~(1 << c);
            }
        }

        return mask;
    }

    private static void TuckUnderDeck(IntVec3 cell, Span<EdgeKind> edges, Func<IntVec3, bool> deckNeighbor)
    {
        for (int i = 0; i < 4; i++)
        {
            if (edges[i] != EdgeKind.Exposed && deckNeighbor(cell + GenAdj.CardinalDirections[i]))
            {
                edges[i] = EdgeKind.Linked;
            }
        }
    }

    internal static void WriteCellParts(SectionLayer layer, Thing thing, Vector3 center, ReadOnlySpan<EdgeKind> edges,
        int seamCorners, bool covered, float baseHeight, bool auto)
    {
        Write(layer, thing, covered ? cover : platform, center, 0, outlineBold: 0f, baseHeight);
        for (int side = 0; side < 4; side++)
        {
            if (edges[side] == EdgeKind.Exposed && !covered)
            {
                Write(layer, thing, shoe, center, side, outlineBold: 0f, baseHeight);
            }
        }

        WriteSeams(layer, thing, center, edges, seamCorners, baseHeight, auto);
    }

    private static void WriteSeams(SectionLayer layer, Thing thing, Vector3 center, ReadOnlySpan<EdgeKind> edges,
        int seamCorners, float baseHeight, bool auto)
    {
        for (int i = 0; i < 4; i++)
        {
            if (edges[i] == EdgeKind.Seam)
            {
                Write(layer, thing, auto ? seamAuto : seam, center, i, outlineBold: 0f, baseHeight);
            }

            if ((seamCorners & (1 << i)) != 0)
            {
                Write(layer, thing, auto ? seamCornerAuto : seamCorner, center, i, outlineBold: 0f, baseHeight);
            }
        }
    }

    internal static void WriteCover(SectionLayer layer, Thing thing, IntVec3 cell, ReadOnlySpan<EdgeKind> edges,
        int seamCorners, float baseHeight, bool auto)
    {
        Write(layer, thing, cover, Center(cell), 0, outlineBold: 0f, baseHeight);
        WriteSeams(layer, thing, Center(cell), edges, seamCorners, baseHeight, auto);
    }

    internal static void WriteRib(SectionLayer layer, Thing thing, IntVec3 cell, float baseHeight)
    {
        Write(layer, thing, rib, Center(cell), 0, outlineBold: 0f, baseHeight);
    }

    internal static void WriteWell(SectionLayer layer, Thing thing, IntVec3 cell, int side, float baseHeight,
        bool openBack, WellSlot slot)
    {
        if (!ModelBaker.WritePart(layer, thing, WellModel(openBack, slot), Center(cell),
                Quaternion.AngleAxis(90f * side, Vector3.up),
                Vector3.zero, baseHeight, Color.white, 0f))
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_IsoRim_WritePartRejectedWellSegment"));
        }
    }

    internal static int EndCount => EndNames.Length;

    internal static void WriteShell(SectionLayer layer, Thing thing, IntVec3 cell, int side, int strip, bool auto,
        float baseHeight)
    {
        Write(layer, thing, (auto ? shellsAuto : shells)[strip], Center(cell), side, outlineBold: 0f, baseHeight);
    }

    internal static Vector3 Center(IntVec3 cell)
    {
        return new Vector3(cell.x + 0.5f, 0f, cell.z + 0.5f);
    }

    private static void Write(SectionLayer layer, Thing thing, Model model, Vector3 center, int side,
        float outlineBold, float baseHeight = 0f)
    {
        ModelBaker.WritePart(layer, thing, model, center, Quaternion.AngleAxis(90f * side, Vector3.up), Vector3.zero,
            baseHeight, Color.white, outlineBold);
    }

    private static void WriteGlow(SectionLayer layer, Model glow, Color32[] colors, Vector3 center, int side,
        bool glowUnder, bool warning = false)
    {
        LayerSubMesh sub = MeshWriter.Sub(layer,
            warning ? SectionLayer_ULS_ControllerGlow.WarningLight(glowMaterial) : glowMaterial);
        Quaternion turn = Quaternion.AngleAxis(90f * side, Vector3.up);
        float squash = View3D.Squash;
        for (int k = 0; k < glow.positions.Length; k++)
        {
            Vector3 p = turn * glow.positions[k];
            sub.tris.Add(sub.verts.Count);
            sub.verts.Add(new Vector3(center.x + p.x, p.y / squash, center.z + p.z));
            Color32 color = colors[k];
            if (sampleBuried)
            {
                color.a = (byte)MathF.Round(color.a *
                                            ULS_ControllerCoverGlow.VisibilityAt(p.x + 0.5f, p.z + 0.5f, glowUnder));
            }

            sub.colors.Add(color);
            sub.uvs.Add(default);
        }
    }

    private static Color32[] GlowColors(Model glow, Color? tint)
    {
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        for (int k = 0; k < glow.positions.Length; k++)
        {
            if (MaterialIs(glow, k, GlowCoreMaterial))
            {
                Vector3 c = glow.positions[k];
                minX = MathF.Min(minX, c.x);
                maxX = MathF.Max(maxX, c.x);
                minZ = MathF.Min(minZ, c.z);
                maxZ = MathF.Max(maxZ, c.z);
            }
        }

        Color32[] colors = new Color32[glow.positions.Length];
        for (int k = 0; k < colors.Length; k++)
        {
            Vector3 p = glow.positions[k];
            bool inner = p.x > minX && p.x < maxX && p.z > minZ && p.z < maxZ;
            float alpha = MaterialIs(glow, k, GlowCoreMaterial) ? 1f : inner ? HaloAlpha : 0f;
            Color32 c = R3DMaterials.Shaded(tint ?? glow.colors[k], 1f);
            c.a = (byte)MathF.Round(alpha * 255f);
            colors[k] = c;
        }

        return colors;
    }

    private static Color32[] BandGlowColors(Model glow, Color target)
    {
        Color core = new Color(MathF.Min(1f, target.r + BandGlowCoreLift), MathF.Min(1f, target.g + BandGlowCoreLift),
            MathF.Min(1f, target.b + BandGlowCoreLift));
        Color32[] colors = new Color32[glow.positions.Length];
        for (int k = 0; k < colors.Length; k++)
        {
            bool isCore = MaterialIs(glow, k, BandGlowCoreMaterial);
            float d = glow.positions[k].z - 0.5f;
            bool inner = d > BandNear - 1e-4f && d < BandFar + 1e-4f;
            Color32 c = R3DMaterials.Shaded(isCore ? core : target, 1f);
            c.a = (byte)MathF.Round((isCore ? 1f : inner ? BandHaloAlpha : 0f) * 255f);
            colors[k] = c;
        }

        return colors;
    }

    private static Color32[] BandIdleColors(Model core, Color target)
    {
        Color32 c = R3DMaterials.Shaded(Color.Lerp(BandOff, target, 0.5f), 1f);
        c.a = byte.MaxValue;
        Color32[] colors = new Color32[core.positions.Length];
        Array.Fill(colors, c);
        return colors;
    }

    private static Model Recolored(Model src, string part, string material, Color color)
    {
        Model model = ObjLoader.Merge(new List<Model> { src });
        bool found = false;
        for (int k = 0; k < model.colors.Length; k++)
        {
            if (MaterialIs(model, k, material))
            {
                model.colors[k] = color;
                found = true;
            }
        }

        if (!found)
        {
            throw new UnusablePart(part);
        }

        return model;
    }

    private static Model OnlyMaterial(Model src, string part, string material)
    {
        Model model = ObjLoader.Merge(new List<Model> { src });
        int count = model.positions.Length;
        List<int> kept = new List<int>(count);
        for (int j = 0; j + 2 < count; j += 3)
        {
            if (MaterialIs(model, j, material))
            {
                kept.Add(j);
                kept.Add(j + 1);
                kept.Add(j + 2);
            }
        }

        if (kept.Count == 0)
        {
            throw new UnusablePart(part);
        }

        KeepVertices(model, part, kept, count);
        return model;
    }

    private static void EnsureGlowSlot(int slot)
    {
        while (panelGlowColorsAuto.Length <= slot)
        {
            int i = panelGlowColorsAuto.Length;
            Color color = ULS_TargetColors.ColorOfSlot(i);
            Array.Resize(ref panelGlowColorsAuto, i + 1);
            Array.Resize(ref bandGlowColors, i + 1);
            Array.Resize(ref bandIdleColors, i + 1);
            panelGlowColorsAuto[i] = GlowColors(panelGlow, color);
            bandGlowColors[i] = new Color32[frames.Length][];
            bandIdleColors[i] = new Color32[frames.Length][];
            for (int strip = 0; strip < frames.Length; strip++)
            {
                bandGlowColors[i][strip] = BandGlowColors(bandGlows[strip], color);
                bandIdleColors[i][strip] = BandIdleColors(bandCores[strip], color);
            }
        }
    }

    private const string SlotMaterial = "uls_well_slot";

    private const string WellPanelMaterial = "uls_well";
    private static int wellPanelVertex;

    internal static Color32 WellPanelColor(Thing thing)
    {
        Color color = well.colors[wellPanelVertex];
        if (WellPanelSheet)
        {
            color *= R3DTextures.SheetTint(thing);
        }

        return R3DMaterials.Shaded(color, 1f);
    }

    internal static Color32 WellPanelTint(Thing thing)
    {
        return WellPanelSheet ? R3DMaterials.Shaded(R3DTextures.SheetTint(thing), 1f) : new Color32(255, 255, 255, 255);
    }

    private static bool WellPanelSheet =>
        well.materials[well.material[wellPanelVertex]].sheet && R3DTextures.HasSheet(well);

    private static int FirstTriangleOf(Model model, string part, string material)
    {
        for (int j = 0; j + 2 < model.positions.Length; j += 3)
        {
            if (MaterialIs(model, j, material))
            {
                return j;
            }
        }

        throw new UnusablePart(part);
    }

    private static bool MaterialIs(Model model, int k, string name)
    {
        return string.Equals(model.materials[model.material[k]].name, name, StringComparison.OrdinalIgnoreCase);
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
        try
        {
            LoadAll();
        }
        catch (UnusablePart unusable)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_ControllerModelUnusable", Folder, unusable.Part);
            return false;
        }

        loaded = true;
        return true;
    }

    private static void LoadAll()
    {
        string root = LoadedModManager.GetMod<UniversalLiftStructureMod>().Content.RootDir;
        platform = Small(Load(root, "platform"));
        shoe = Small(Load(root, "shoe"));
        seam = Small(Load(root, "seam"));
        seamAuto = Small(Load(root, "seam_auto"));
        seamCorner = Small(Load(root, "seam_corner"));
        seamCornerAuto = Small(Load(root, "seam_corner_auto"));
        cover = Small(Load(root, "cover"));
        well = WithoutHiddenWellFaces(Small(Load(root, "well")), "well", keepOutward: false);
        wellOpenBack = WithoutHiddenWellFaces(Small(Load(root, "well")), "well", keepOutward: true);
        wellSlotCover = WithoutHiddenWellFaces(Small(Load(root, "well_slot_cover")), "well_slot_cover", keepOutward: false, SlotMaterial);
        wellSlotRib = WithoutHiddenWellFaces(Small(Load(root, "well_slot_rib")), "well_slot_rib", keepOutward: false, SlotMaterial);
        rib = Small(Load(root, "rib"));
        panel = Small(Load(root, "panel"));
        panelSocket = Small(Load(root, "panel_socket"));
        panelGlow = Load(root, "panel_glow");
        glowMaterial = R3DMaterials.Make(GlowShader, "ULS_ControllerLampGlow", GlowQueue);
        if (glowMaterial == null)
        {
            unreadable.Add(GlowShader);
        }

        for (int start = 0; start < EndNames.Length; start++)
        {
            for (int end = 0; end < EndNames.Length; end++)
            {
                string ends = EndNames[start] + "_" + EndNames[end];
                int strip = start * EndNames.Length + end;
                Model frame = Load(root, "frame_" + ends);
                Model frameAuto = Load(root, "frame_auto_" + ends);
                if (frame != null)
                {
                    SkipInnerOutline(frame);
                }

                if (frameAuto != null)
                {
                    SkipInnerOutline(frameAuto);
                }

                frames[strip] = frame;
                framesAuto[strip] = frameAuto;
                shells[strip] = Small(Load(root, "well_shell_" + ends));
                shellsAuto[strip] = Small(Load(root, "well_shell_auto_" + ends));
                bandGlows[strip] = Load(root, "band_glow_" + ends);
            }
        }

        if (unreadable.Count > 0)
        {
            throw new UnusablePart(string.Join(", ", unreadable));
        }

        wellPanelVertex = FirstTriangleOf(well, "well", WellPanelMaterial);
        panelIdleManual = Recolored(panel, "panel", LampMaterial, LampIdleManual);
        panelGlowColors = GlowColors(panelGlow, null);
        for (int strip = 0; strip < frames.Length; strip++)
        {
            string glowName = "band_glow_" + EndNames[strip / EndNames.Length] + "_" + EndNames[strip % EndNames.Length];
            bandCores[strip] = OnlyMaterial(bandGlows[strip], glowName, BandGlowCoreMaterial);
        }

        plainTops = MeasureTops(textured: false);
        texturedTops = MeasureTops(textured: true);
    }

    private static Model Load(string root, string name)
    {
        Model model = ModelLibrary.LoadFile(PathOf(root, name));
        if (model == null && !unreadable.Contains(name))
        {
            unreadable.Add(name);
        }

        return model;
    }

    private static string PathOf(string root, string name)
    {
        return Path.GetFullPath(Path.Combine(root, Folder + name + ".obj"));
    }

    private static Model Small(Model model)
    {
        return model == null ? null : ObjLoader.WithoutSmallOutlines(model, OutlineMinSize);
    }

    private static Model WithoutHiddenWellFaces(Model model, string part, bool keepOutward, string keepMaterial = null)
    {
        if (model == null)
        {
            return null;
        }

        int count = model.positions.Length;
        float outward = Math.Sign(model.minZ + model.maxZ);
        if (outward == 0f)
        {
            throw new UnusablePart(part);
        }

        List<int> kept = new List<int>(count);
        for (int j = 0; j + 2 < count; j += 3)
        {
            Vector3 normal = (model.normals[j] + model.normals[j + 1] + model.normals[j + 2]).normalized;
            if ((normal.y < -0.5f || !keepOutward && normal.z * outward > 0.5f) &&
                (keepMaterial == null || !MaterialIs(model, j, keepMaterial)))
            {
                continue;
            }

            kept.Add(j);
            kept.Add(j + 1);
            kept.Add(j + 2);
        }

        KeepVertices(model, part, kept, count);
        return model;
    }

    private static void KeepVertices(Model model, string part, List<int> kept, int count)
    {
        model.positions = Keep(model.positions, part, kept, count);
        model.normals = Keep(model.normals, part, kept, count);
        model.colors = Keep(model.colors, part, kept, count);
        model.tinted = Keep(model.tinted, part, kept, count);
        model.uvs = Keep(model.uvs, part, kept, count);
        model.material = Keep(model.material, part, kept, count);
        model.hull = Keep(model.hull, part, kept, count);
        model.noOutline = Keep(model.noOutline, part, kept, count);
        model.ownColor = Keep(model.ownColor, part, kept, count);
    }

    private static T[] Keep<T>(T[] values, string part, List<int> kept, int count)
    {
        if (values == null)
        {
            return null;
        }

        if (values.Length != count)
        {
            throw new UnusablePart(part);
        }

        T[] result = new T[kept.Count];
        for (int i = 0; i < kept.Count; i++)
        {
            result[i] = values[kept[i]];
        }

        return result;
    }

    private static void SkipInnerOutline(Model frame)
    {
        frame.noOutline ??= new bool[frame.positions.Length];
        for (int k = 0; k < frame.positions.Length; k++)
        {
            if (Array.Exists(FrameInnerMaterials, name => MaterialIs(frame, k, name)))
            {
                frame.noOutline[k] = true;
            }
        }
    }

    private sealed class UnusablePart(string part) : Exception(part)
    {
        internal string Part { get; } = part;
    }
}
