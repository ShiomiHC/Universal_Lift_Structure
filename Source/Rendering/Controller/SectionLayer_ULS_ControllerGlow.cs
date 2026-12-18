namespace Universal_Lift_Structure;

public class SectionLayer_ULS_ControllerGlow : SectionLayer
{
    public SectionLayer_ULS_ControllerGlow(Section section)
        : base(section)
    {
        relevantChangeTypes = (ulong)ULS_MapMeshFlagDefOf.ULS_ControllerGlow | (ulong)MapMeshFlagDefOf.Snow |
                              (ulong)MapMeshFlagDefOf.Sand |
                              (ulong)MapMeshFlagDefOf.Buildings | (ulong)MapMeshFlagDefOf.FogOfWar |
                              (ulong)MapMeshFlagDefOf.Terrain;
    }

    private static readonly Dictionary<Material, Material> warningLights = new();
    private static int lastFrame = -1;
    private static float phase;
    private static float alpha;

    internal static Material WarningLight(Material source)
    {
        if (!warningLights.TryGetValue(source, out Material light))
        {
            light = new Material(source);
            warningLights.Add(source, light);
            SetBrightness(source, light);
        }

        return light;
    }

    private static void SetBrightness(Material source, Material light)
    {
        Color color = source.color;
        color.a *= alpha;
        light.color = color;
    }

    internal static void UpdateWarningLights()
    {
        if (Find.TickManager.Paused || lastFrame == RealTime.frameCount)
        {
            return;
        }

        lastFrame = RealTime.frameCount;
        const float period = 1f;
        const float rise = 0.08f;
        phase = (phase + RealTime.realDeltaTime) % period;
        float t = phase < rise ? phase / rise : (period - phase) / (period - rise);
        alpha = phase < rise ? t : t * t;
        foreach (var (source, light) in warningLights)
        {
            SetBrightness(source, light);
        }
    }

    internal static bool LightsEmpty => warningLights.Count == 0;

    internal static void ClearLights()
    {
        foreach (Material light in warningLights.Values)
        {
            UnityEngine.Object.Destroy(light);
        }

        warningLights.Clear();
        lastFrame = -1;
        phase = alpha = 0f;
    }

    public override void Regenerate()
    {
        ClearSubMeshes(MeshParts.All);
        Map map = Map;
        foreach (IntVec3 cell in section.CellRect)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) &&
                (controller.def.seeThroughFog || !map.fogGrid.IsFogged(cell)) &&
                ULS_ControllerPaint.Of(controller).StaticPrinted)
            {
                ULS_LiftPresenter lift = ULS_LiftPresenter.BeginThingPrint(this, controller);
                try
                {
                    ULS_ControllerFrame.PrintGroupIndicators(this, controller, cell);
                }
                finally
                {
                    lift?.EndThingPrint();
                }
            }
        }

        FinalizeMesh(MeshParts.All);
    }
}
