namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    private const float PlantPlaneQuantization = 1024f;

    private const float PlantTopVerticesAltitudeBias = 0.1f;

    private const float PlantSnowAltitudeOffset = 0.0003658537f;

    private static readonly Dictionary<(int size, bool flipUv, byte wind, bool ghost), Mesh> plantPlanes = new();

    [ULS_ScratchBuffer]
    private static readonly List<Vector3> plantPlaneVertsScratch = new List<Vector3>();

    [ULS_ScratchBuffer]
    private static readonly List<Vector2> plantPlaneUvScratch = new List<Vector2>();

    [ULS_ScratchBuffer]
    private static readonly List<Color32> plantPlaneColorsScratch = new List<Color32>();

    [ULS_ScratchBuffer]
    private static readonly List<int> plantPlaneTrianglesScratch = new List<int>();

    internal static bool IsPlantPlaneCacheEmpty => plantPlanes.Count == 0;

    internal static void ClearPlantPlaneMeshes()
    {
        foreach (Mesh mesh in plantPlanes.Values)
        {
            mesh.Dispose();
        }

        plantPlanes.Clear();
    }

    private static void CollectPlantParts(Plant plant, IntVec3 cell, Map map, float southRel,
        List<ULS_LiftPart> parts)
    {
        ThingDef def = plant.def;
        Graphic graphic = plant.Graphic;
        if (graphic == null || def.plant == null)
        {
            return;
        }

        bool ghost = map == null;
        bool snowy = !ghost && cell.InBounds(map) && ULS_PlatformCover.PlatformSnowAt(map, cell) > 0.8f;
        Rand.PushState();
        Rand.Seed = cell.GetHashCode();
        float growth = plant.Growth;
        int meshCount = Math.Max(1, (int)MathF.Ceiling(growth * def.plant.maxMeshCount));
        float visualSize = def.plant.visualSizeRange.LerpThroughRange(growth);
        float size = def.graphicData.drawSize.x * visualSize;
        byte wind = PlantUtility.GetWindExposure(plant);
        int gridSide = PlantGridSide(def.plant.maxMeshCount);
        Vector3 cellCenter = new Vector3(cell.x + 0.5f, def.Altitude, cell.z + 0.5f);
        int printed = 0;
        foreach (int index in PlantPosIndices.GetPositionIndices(plant))
        {
            Vector3 position;
            if (def.plant.maxMeshCount == 1)
            {
                position = cellCenter + Gen.RandomHorizontalVector(0.05f);
                if (position.z - visualSize / 2f < cell.z)
                {
                    position.z = cell.z + visualSize / 2f;
                }
            }
            else
            {
                float step = 1f / gridSide;
                position = new Vector3(cell.x + 0.5f * step + index / gridSide * step, def.Altitude,
                    cell.z + 0.5f * step + index % gridSide * step);
                position += Gen.RandomHorizontalVector(step * 0.3f);
            }

            bool flipUv = Rand.Bool;
            Graphic snowGraphic = snowy ? plant.SnowOverlayGraphic : null;
            Material snowMaterial = snowGraphic?.MatSingleFor(plant);
            Material material = graphic.MatSingleFor(plant);
            if (graphic is Graphic_Random random)
            {
                int sub = Rand.Range(0, random.SubGraphicsCount);
                material = random.SubGraphicAtIndex(sub).MatSingle;
                if (snowGraphic is Graphic_Random snowRandom)
                {
                    snowMaterial = snowRandom.SubGraphicAtIndex(sub).MatSingle;
                }
            }

            Mesh mesh = PlantPlane(size, flipUv, wind, ghost);
            Vector3 local = new Vector3(position.x - cellCenter.x, position.y, position.z - cellCenter.z);
            parts.Add(new ULS_LiftPart(mesh, Matrix4x4.Translate(local), material, 0, southRel,
                "uls_lift_clip_content"));
            if (snowMaterial != null)
            {
                parts.Add(new ULS_LiftPart(mesh,
                    Matrix4x4.Translate(local + new Vector3(0f, PlantSnowAltitudeOffset, 0f)), snowMaterial, 0,
                    southRel, "uls_lift_clip_content"));
            }

            printed++;
            if (printed >= meshCount)
            {
                break;
            }
        }

        Rand.PopState();
    }

    private static int PlantGridSide(int maxMeshCount)
    {
        return maxMeshCount switch
        {
            4 => 2,
            9 => 3,
            16 => 4,
            25 => 5,
            _ => 1
        };
    }

    private static Mesh PlantPlane(float size, bool flipUv, byte wind, bool ghost)
    {
        int key = (int)MathF.Round(size * PlantPlaneQuantization);
        wind = ghost ? (byte)0 : wind;
        if (plantPlanes.TryGetValue((key, flipUv, wind, ghost), out Mesh cached))
        {
            return cached;
        }

        float half = key / PlantPlaneQuantization * 0.5f;
        plantPlaneVertsScratch.Clear();
        plantPlaneVertsScratch.Add(new Vector3(-half, 0f, -half));
        plantPlaneVertsScratch.Add(new Vector3(-half, PlantTopVerticesAltitudeBias, half));
        plantPlaneVertsScratch.Add(new Vector3(half, PlantTopVerticesAltitudeBias, half));
        plantPlaneVertsScratch.Add(new Vector3(half, 0f, -half));
        plantPlaneUvScratch.Clear();
        if (flipUv)
        {
            plantPlaneUvScratch.Add(new Vector2(1f, 0f));
            plantPlaneUvScratch.Add(new Vector2(1f, 1f));
            plantPlaneUvScratch.Add(new Vector2(0f, 1f));
            plantPlaneUvScratch.Add(new Vector2(0f, 0f));
        }
        else
        {
            plantPlaneUvScratch.Add(new Vector2(0f, 0f));
            plantPlaneUvScratch.Add(new Vector2(0f, 1f));
            plantPlaneUvScratch.Add(new Vector2(1f, 1f));
            plantPlaneUvScratch.Add(new Vector2(1f, 0f));
        }

        plantPlaneColorsScratch.Clear();
        Color32 bottom = ghost ? Color.white : new Color32(0, 0, 0, 0);
        Color32 top = ghost ? Color.white : new Color32(0, 0, 0, wind);
        plantPlaneColorsScratch.Add(bottom);
        plantPlaneColorsScratch.Add(top);
        plantPlaneColorsScratch.Add(top);
        plantPlaneColorsScratch.Add(bottom);
        plantPlaneTrianglesScratch.Clear();
        plantPlaneTrianglesScratch.AddRange(new[] { 0, 1, 2, 0, 2, 3 });
        Mesh mesh = ULS_EngineMeshWriter.NewMesh("uls_plant_plane");
        ULS_EngineMeshWriter.Write(mesh, plantPlaneVertsScratch, plantPlaneTrianglesScratch, null,
            recalculateNormals: true, null, plantPlaneColorsScratch, plantPlaneUvScratch);
        plantPlaneVertsScratch.Clear();
        plantPlaneUvScratch.Clear();
        plantPlaneColorsScratch.Clear();
        plantPlaneTrianglesScratch.Clear();
        plantPlanes.Add((key, flipUv, wind, ghost), mesh);
        return mesh;
    }
}
