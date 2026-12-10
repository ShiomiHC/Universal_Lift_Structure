namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    private const float PlatformDarkest = 0.35f;

    private const int PlatformShadeSteps = 128;

    private static readonly Dictionary<(Material source, int step), Material> platformShadeMaterials =
        new Dictionary<(Material source, int step), Material>();

    internal static float PlatformBrightness(float sinkDepth, int shaftSpan)
    {
        float depth = Math.Max(0f, sinkDepth);
        if (!(depth > 0f))
        {
            return 1f;
        }

        float halfSpan = Math.Max(1, shaftSpan) * 0.5f;
        float skyView = halfSpan / MathF.Sqrt(halfSpan * halfSpan + depth * depth);
        return PlatformDarkest + (1f - PlatformDarkest) * skyView;
    }

    private static int PlatformShadeStep(float brightness)
    {
        float darkness = Math.Clamp((1f - brightness) / (1f - PlatformDarkest), 0f, 1f);
        return (int)MathF.Round(darkness * PlatformShadeSteps);
    }

    private static float PlatformShadeStepBrightness(int step)
    {
        return float.Lerp(1f, PlatformDarkest, step / (float)PlatformShadeSteps);
    }

    internal static float SteppedPlatformBrightness(float brightness)
    {
        return PlatformShadeStepBrightness(PlatformShadeStep(brightness));
    }

    internal static Material PlatformShadeMaterial(Material source, float brightness)
    {
        int step = PlatformShadeStep(brightness);
        if (step == 0)
        {
            return source;
        }

        if (!platformShadeMaterials.TryGetValue((source, step), out Material shaded))
        {
            float stepBrightness = PlatformShadeStepBrightness(step);
            shaded = new Material(source);
            shaded.color = source.color * new Color(stepBrightness, stepBrightness, stepBrightness, 1f);
            platformShadeMaterials.Add((source, step), shaded);
        }

        return shaded;
    }

    internal static int ShaftSpan(HashSet<IntVec3> memberCells)
    {
        if (memberCells == null || memberCells.Count == 0)
        {
            return 1;
        }

        int minX = int.MaxValue;
        int maxX = int.MinValue;
        int minZ = int.MaxValue;
        int maxZ = int.MinValue;
        foreach (IntVec3 cell in memberCells)
        {
            minX = Math.Min(minX, cell.x);
            maxX = Math.Max(maxX, cell.x);
            minZ = Math.Min(minZ, cell.z);
            maxZ = Math.Max(maxZ, cell.z);
        }

        return Math.Min(maxX - minX, maxZ - minZ) + 1;
    }

    internal static void ClearPlatformShadeMaterials()
    {
        foreach (Material material in platformShadeMaterials.Values)
        {
            UnityEngine.Object.Destroy(material);
        }

        platformShadeMaterials.Clear();
    }

    internal static bool IsPlatformShadeCacheEmpty => platformShadeMaterials.Count == 0;
}
