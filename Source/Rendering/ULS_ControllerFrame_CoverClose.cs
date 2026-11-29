namespace Universal_Lift_Structure;

internal static partial class ULS_ControllerFrame
{
    internal const int CoverCloseSteps = 64;

    private const float RibQuadWidth = ULS_CoverCloseLayout.RibWidth;

    private static float CoverCloseAltitude => AltitudeLayer.Filth.AltitudeFor() - 0.012f;
    private const float CoverCloseRibDrop = 0.002f;
    private const float CoverCloseCoverLift = 0.002f;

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

            float centerX = rib.cell.x + 0.5f + Quantize(rib.offsetEast);
            int keep = Math.Clamp((int)MathF.Round((rib.eastBound - centerX) * CoverCloseSteps) + RibCenterSteps,
                0, CoverCloseRibMeshes.Length - 1);
            if (keep > 0)
            {
                ULS_MeshDraw.Draw(RibMesh(keep),
                    Matrix4x4.Translate(new Vector3(centerX, altitude - CoverCloseRibDrop, rib.cell.z + 0.5f)),
                    OverWater(ULS_Materials.ControllerRib, OverWaterLook(controller)));
            }
        }

        foreach (ULS_CoverClosePlate plate in coverClosePlates)
        {
            if (!ULS_Utility.TryGetControllerAt(map, plate.cell, out Building_LiftController controller) ||
                !ULS_GroupLiftDraw.CellDrawable(map, controller.def, plate.cell, viewRect))
            {
                continue;
            }

            float offset = Quantize(plate.offsetNorth);
            int keep = Math.Clamp((int)MathF.Round((plate.northBound - (plate.cell.z + offset)) * CoverCloseSteps), 0,
                CoverCloseSteps);
            if (keep > 0)
            {
                ClassifyController(map, comp, plate.cell, context.groupId, edges, corners);
                Material atlas = OverWaterLook(controller)
                    ? ULS_LiftPresenter.ForOverWater(ULS_Materials.ControllerCoverAtlas)
                    : ULS_Materials.ControllerCoverAtlas;
                ULS_MeshDraw.Draw(PlateMesh(keep),
                    Matrix4x4.Translate(new Vector3(plate.cell.x + 0.5f, altitude, plate.cell.z + 0.5f + offset)),
                    MaterialAtlasPool.SubMaterialFromAtlas(atlas,
                        (LinkDirections)MaskWhere(edges, EdgeKind.Linked, EdgeKind.Seam)));
            }

            DrawCoverPlateCover(map, controller, plate.cell, keep,
                Matrix4x4.Translate(new Vector3(plate.cell.x + 0.5f, altitude + CoverCloseCoverLift,
                    plate.cell.z + 0.5f + offset)));
        }
    }

    internal static float CoverCloseTopAltitude => CoverCloseAltitude + CoverCloseCoverLift + CoverPlateLift + 0.004f;

    internal static void CollectCoverCloseRects(ULS_GroupDrawContext context, List<Rect> into)
    {
        into.Clear();
        ULS_CoverCloseLayout.Collect(context.memberCells, context.coverSlide01, coverClosePlates, coverCloseRibs);
        foreach (ULS_CoverClosePlate plate in coverClosePlates)
        {
            float south = plate.cell.z + Quantize(plate.offsetNorth);
            int keep = Math.Clamp((int)MathF.Round((plate.northBound - south) * CoverCloseSteps), 0, CoverCloseSteps);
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
                OverWater(ULS_TransitCoverDraw.Results[i].material, overWater));
        }
    }

    internal static float ShaftCoverPlateAltitude => ShaftBandAltitude + ShaftCoverPlateLift;

    private static float Quantize(float cells)
    {
        return MathF.Round(cells * CoverCloseSteps) / CoverCloseSteps;
    }

    private static Mesh PlateMesh(int keep)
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

    private static Mesh RibMesh(int keep)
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
