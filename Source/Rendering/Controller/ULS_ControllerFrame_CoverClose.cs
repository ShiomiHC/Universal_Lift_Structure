namespace Universal_Lift_Structure;

internal static partial class ULS_ControllerFrame
{
    internal const int CoverCloseSteps = 64;

    private const float RibQuadWidth = ULS_CoverCloseLayout.RibWidth;

    internal static float CoverCloseAltitude => AltitudeLayer.Filth.AltitudeFor() - 0.012f;
    internal const float CoverCloseRibDrop = 0.002f;
    internal const float CoverCloseSeamLift = 0.001f;
    internal const float CoverCloseCoverLift = 0.002f;

    internal static float CoverCloseBottom => CoverCloseAltitude - CoverCloseRibDrop;

    [ULS_ScratchBuffer]
    private static readonly List<ULS_CoverClosePlate> coverClosePlates = new List<ULS_CoverClosePlate>();

    [ULS_ScratchBuffer]
    private static readonly List<ULS_CoverCloseRib> coverCloseRibs = new List<ULS_CoverCloseRib>();

    private static readonly Mesh[] CoverClosePlateMeshes = new Mesh[CoverCloseSteps + 1];

    private const int RibCenterSteps = (int)(RibQuadWidth / 2f * CoverCloseSteps) + 1;

    private static readonly Mesh[] CoverCloseRibMeshes = new Mesh[2 * RibCenterSteps + 1];

    internal static void DrawCoverClose(ULS_GroupDrawContext context, CellRect viewRect)
    {
        Map map = context.map;
        ULS_ControllerGroupMapComponent comp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        ULS_CoverCloseLayout.Collect(context.memberCells, context.coverSlide01, coverClosePlates, coverCloseRibs);
        float altitude = CoverCloseAltitude;
        Span<EdgeKind> edges = stackalloc EdgeKind[4];
        Span<CornerKind> corners = stackalloc CornerKind[4];

        foreach (ULS_CoverCloseRib rib in coverCloseRibs)
        {
            if (!ULS_Utility.TryGetControllerAt(map, rib.cell, out Building_LiftController controller) ||
                !ULS_GroupLiftDraw.CellDrawable(map, controller.def, rib.cell, viewRect))
            {
                continue;
            }

            float centerX = CoverCloseRibCenterX(rib.cell, rib.offsetEast);
            int keep = CoverCloseRibKeep(rib.eastBound, centerX);
            if (keep > 0)
            {
                ULS_MeshDraw.Draw(CoverCloseRibMesh(keep),
                    Matrix4x4.Translate(new Vector3(centerX, altitude - CoverCloseRibDrop, rib.cell.z + 0.5f)),
                    CoverCloseRibMaterial(controller), ULS_ClipBuffer.None);
            }
        }

        foreach (ULS_CoverClosePlate plate in coverClosePlates)
        {
            if (!ULS_Utility.TryGetControllerAt(map, plate.cell, out Building_LiftController controller) ||
                !ULS_GroupLiftDraw.CellDrawable(map, controller.def, plate.cell, viewRect))
            {
                continue;
            }

            float offset = CoverCloseQuantize(plate.offsetNorth);
            int keep = CoverClosePlateKeep(plate.northBound, plate.cell.z + offset);
            if (keep > 0)
            {
                ClassifyController(map, comp, plate.cell, context.groupId, edges, corners);
                ULS_MeshDraw.Draw(CoverClosePlateMesh(keep),
                    Matrix4x4.Translate(new Vector3(plate.cell.x + 0.5f, altitude, plate.cell.z + 0.5f + offset)),
                    CoverClosePlateMaterial(controller, edges), ULS_ClipBuffer.None);
                CoverCloseSeamMaterials(map, controller, plate.cell, context.groupId, edges, corners, out Material seam,
                    out Material seamCorner);
                Matrix4x4 seamMatrix = Matrix4x4.Translate(new Vector3(plate.cell.x + 0.5f, altitude + CoverCloseSeamLift,
                    plate.cell.z + 0.5f + offset));
                if (seam != null)
                {
                    ULS_MeshDraw.Draw(CoverClosePlateMesh(keep), seamMatrix, seam, ULS_ClipBuffer.None);
                }

                if (seamCorner != null)
                {
                    ULS_MeshDraw.Draw(CoverClosePlateMesh(keep), seamMatrix, seamCorner, ULS_ClipBuffer.None);
                }
            }

            DrawCoverPlateCover(map, controller, plate.cell, keep,
                Matrix4x4.Translate(new Vector3(plate.cell.x + 0.5f, altitude + CoverCloseCoverLift,
                    plate.cell.z + 0.5f + offset)));
        }
    }

    internal static float CoverCloseTopAltitude => CoverCloseAltitude + CoverCloseCoverLift + CoverPlateLift + 0.004f;

    internal static void CollectCoverCloseRects(ULS_GroupDrawContext context, List<Rect> into)
    {
        if (context.run != null && context.run.drawPlan.TryCopyCoverCloseRects(into))
        {
            return;
        }

        into.Clear();
        ULS_CoverCloseLayout.Collect(context.memberCells, context.coverSlide01, coverClosePlates, coverCloseRibs);
        foreach (ULS_CoverClosePlate plate in coverClosePlates)
        {
            float south = plate.cell.z + CoverCloseQuantize(plate.offsetNorth);
            int keep = CoverClosePlateKeep(plate.northBound, south);
            if (keep > 0)
            {
                into.Add(new Rect(plate.cell.x, south, 1f, keep / (float)CoverCloseSteps));
            }
        }
    }

    internal static void DrawCoverPlateCover(Map map, Building_LiftController controller, IntVec3 cell, int keep,
        Matrix4x4 matrix)
    {
        if (keep <= 0)
        {
            return;
        }

        int count = ULS_TransitCoverDraw.Collect(map, controller, cell, ULS_TransitCoverDraw.Part.CoverPlate,
            keepSouth: keep);
        bool overWater = OverWaterLook(controller);
        for (int i = 0; i < count; i++)
        {
            ULS_MeshDraw.Draw(ULS_TransitCoverDraw.Results[i].mesh, matrix,
                OverWater(ULS_TransitCoverDraw.Results[i].material, overWater), ULS_ClipBuffer.None);
        }
    }

    internal static float ShaftCoverPlateAltitude => ShaftBandAltitude + ShaftCoverPlateLift;

    internal static float CoverCloseQuantize(float cells)
    {
        return MathF.Round(cells * CoverCloseSteps) / CoverCloseSteps;
    }

    internal static int CoverClosePlateKeep(float northBound, float south)
    {
        return Math.Clamp((int)MathF.Round((northBound - south) * CoverCloseSteps), 0, CoverCloseSteps);
    }

    internal static float CoverCloseRibCenterX(IntVec3 cell, float offsetEast)
    {
        return cell.x + 0.5f + CoverCloseQuantize(offsetEast);
    }

    internal static int CoverCloseRibKeep(float eastBound, float centerX)
    {
        return Math.Clamp((int)MathF.Round((eastBound - centerX) * CoverCloseSteps) + RibCenterSteps, 0,
            CoverCloseRibMeshes.Length - 1);
    }

    internal static Material CoverClosePlateMaterial(Building_LiftController controller, ReadOnlySpan<EdgeKind> edges)
    {
        Material atlas = OverWaterLook(controller)
            ? ULS_LiftPresenter.ForOverWater(ULS_Materials.ControllerCoverAtlas)
            : ULS_Materials.ControllerCoverAtlas;
        return MaterialAtlasPool.SubMaterialFromAtlas(atlas,
            (LinkDirections)MaskWhere(edges, EdgeKind.Linked, EdgeKind.Seam));
    }

    internal static void CoverCloseSeamMaterials(Map map, Building_LiftController controller, IntVec3 cell, int groupId,
        ReadOnlySpan<EdgeKind> edges, ReadOnlySpan<CornerKind> corners, out Material seam, out Material seamCorner)
    {
        ControllerMaterials materials = MaterialsFor(
            ULS_AutoGroupUtility.IsAutoControllerDef(controller.def) ? ControllerLook.Auto : ControllerLook.Manual,
            usable: false);
        if (OverWaterLook(controller))
        {
            materials = materials.OverWater();
        }

        SeamMaterials(map, cell, groupId, edges, corners, materials, out seam, out seamCorner);
    }

    internal static Material CoverCloseRibMaterial(Building_LiftController controller)
    {
        return OverWater(ULS_Materials.ControllerRib, OverWaterLook(controller));
    }

    internal static Mesh CoverClosePlateMesh(int keep)
    {
        float kept = keep / (float)CoverCloseSteps;
        return CoverClosePlateMeshes[keep] ??= BuildMesh("uls_cover_close_plate_" + keep,
            new[]
            {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, -0.5f + kept),
                new Vector3(0.5f, 0f, -0.5f + kept), new Vector3(0.5f, 0f, -0.5f)
            },
            new[] { new Vector2(0f, 0f), new Vector2(0f, kept), new Vector2(1f, kept), new Vector2(1f, 0f) },
            new[] { 0, 1, 2, 0, 2, 3 });
    }

    internal static Mesh CoverCloseRibMesh(int keep)
    {
        float half = RibQuadWidth / 2f;
        float kept = Math.Min((keep - RibCenterSteps) / (float)CoverCloseSteps + half, RibQuadWidth);
        float u = kept / RibQuadWidth;
        return CoverCloseRibMeshes[keep] ??= BuildMesh("uls_cover_close_rib_" + keep,
            new[]
            {
                new Vector3(-half, 0f, -0.5f), new Vector3(-half, 0f, 0.5f),
                new Vector3(-half + kept, 0f, 0.5f), new Vector3(-half + kept, 0f, -0.5f)
            },
            new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(u, 1f), new Vector2(u, 0f) },
            new[] { 0, 1, 2, 0, 2, 3 });
    }
}
