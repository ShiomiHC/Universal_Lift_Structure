namespace Universal_Lift_Structure;

[StaticConstructorOnStartup]
internal static class ULS_Materials
{
    private const string LinkedDir = "Things/Building/Linked/";
    private const string RuinDir = "Things/Building/Ruin/";

    internal const string ControllerPlacementGhostPath = LinkedDir + "ULS_LiftController_BP_Ghost";

    internal const int RestQueue = 2401;
    internal const int OverhangQueue = RestQueue + 2;
    internal const int RestCoverQueue = RestQueue + 3;

    internal const int RestQueueSpan = RestCoverQueue - RestQueue;

    private static readonly int SideQueue = ShaderDatabase.Transparent.renderQueue + 1;

    static ULS_Materials()
    {
        LiftShaftBase = MaterialPool.MatFrom(LinkedDir + "ULS_LiftShaft_Atlas", ShaderDatabase.Cutout, renderQueue: RestQueue);
        ControllerPlatformAtlas = MaterialPool.MatFrom(LinkedDir + "ULS_LiftController_Atlas", ShaderDatabase.Cutout);
        ControllerCoverAtlas = MaterialPool.MatFrom(LinkedDir + "ULS_LiftController_Cover_Atlas", ShaderDatabase.Cutout, renderQueue: RestQueue);
        ControllerRib = MaterialPool.MatFrom(LinkedDir + "ULS_LiftController_Rib", ShaderDatabase.Cutout, renderQueue: RestQueue);
        ControllerSeamAtlas = MaterialPool.MatFrom(LinkedDir + "ULS_LiftController_Seam_Atlas", ShaderDatabase.Cutout, renderQueue: RestQueue);
        ControllerSeamAtlasAuto =
            MaterialPool.MatFrom(LinkedDir + "ULS_LiftController_Auto_Seam_Atlas", ShaderDatabase.Cutout, renderQueue: RestQueue);
        ControllerSeamCornerAtlas =
            MaterialPool.MatFrom(LinkedDir + "ULS_LiftController_Seam_Corner_Atlas", ShaderDatabase.Cutout, renderQueue: RestQueue);
        ControllerSeamCornerAtlasAuto =
            MaterialPool.MatFrom(LinkedDir + "ULS_LiftController_Auto_Seam_Corner_Atlas", ShaderDatabase.Cutout, renderQueue: RestQueue);
        ControllerFrame = MaterialPool.MatFrom(LinkedDir + "ULS_LiftController_Frame", ShaderDatabase.Cutout, renderQueue: OverhangQueue);
        ControllerFrameAuto =
            MaterialPool.MatFrom(LinkedDir + "ULS_LiftController_Auto_Frame", ShaderDatabase.Cutout, renderQueue: OverhangQueue);
        ControllerPanelManual =
            MaterialPool.MatFrom(LinkedDir + "ULS_LiftController_Panel_Manual", ShaderDatabase.Cutout, renderQueue: OverhangQueue);
        ControllerPanelOff = MaterialPool.MatFrom(LinkedDir + "ULS_LiftController_Panel_Off", ShaderDatabase.Cutout, renderQueue: OverhangQueue);

        Color manualLamp = ULS_ControllerPalette.ManualLamp;
        ControllerIndicatorsManualLit = new ControllerIndicators(null, null, LampHalo(manualLamp),
            LampFace(manualLamp), LampHighlight(manualLamp));
        WaterDeckApron = MaterialPool.MatFrom(LinkedDir + "ULS_WaterDeck_Apron", ShaderDatabase.Cutout, renderQueue: OverhangQueue);
        WaterDeckSide = Array.ConvertAll(WaterDeckSideSuffixes,
            name => MaterialPool.MatFrom(LinkedDir + "ULS_WaterDeck_Side_" + name, ShaderDatabase.Transparent, renderQueue: SideQueue));
        WaterDeckSideSeam = Array.ConvertAll(WaterDeckSideSuffixes,
            name => MaterialPool.MatFrom(LinkedDir + "ULS_WaterDeck_Side_Seam_" + name, ShaderDatabase.Transparent, renderQueue: SideQueue));
        WaterDeckSeamCap = MaterialPool.MatFrom(new MaterialRequest(BaseContent.WhiteTex, ShaderDatabase.Cutout,
            ULS_ControllerPalette.Outline) { renderQueue = OverhangQueue });
        RuinBase = MaterialPool.MatFrom(RuinDir + "ULS_ControllerRuin_Base", ShaderDatabase.Cutout);
        RuinDebris = MaterialPool.MatFrom(RuinDir + "ULS_ControllerRuin_Debris", ShaderDatabase.Cutout);
        RuinSeam = MaterialPool.MatFrom(RuinDir + "ULS_ControllerRuin_Seam", ShaderDatabase.Cutout);
        ControllerFrameBlueprintTexture = ContentFinder<Texture2D>.Get(LinkedDir + "ULS_LiftController_BP_Frame");
    }

    internal static Material LiftShaftBase { get; }

    internal static Material RuinBase { get; }

    internal static Material RuinDebris { get; }

    internal static Material RuinSeam { get; }

    internal static Material ControllerPlatformAtlas { get; }

    internal static Material ControllerCoverAtlas { get; }

    internal static Material ControllerRib { get; }

    internal static Material ControllerSeamAtlas { get; }

    internal static Material ControllerSeamAtlasAuto { get; }

    internal static Material ControllerSeamCornerAtlas { get; }

    internal static Material ControllerSeamCornerAtlasAuto { get; }

    internal static Material ControllerFrame { get; }

    internal static Material ControllerFrameAuto { get; }

    internal static Material ControllerPanelManual { get; }

    internal static Material ControllerPanelOff { get; }

    internal static Color BandIdle(Color target)
    {
        return Color.Lerp(ULS_ControllerPalette.BandOff, target, 0.5f);
    }

    private static Color Lifted(Color color, float lift)
    {
        return new Color(MathF.Min(1f, color.r + lift), MathF.Min(1f, color.g + lift), MathF.Min(1f, color.b + lift));
    }

    private static Material Overlay(string texture, Color color)
    {
        return MaterialPool.MatFrom(LinkedDir + texture, ShaderDatabase.TransparentPostLight, color);
    }

    private static Material LampHalo(Color color) => Overlay("ULS_LiftController_Lamp_Halo", color);

    private static Material LampFace(Color color) => Overlay("ULS_LiftController_Lamp_Face", color);

    private static Material LampHighlight(Color color) => Overlay("ULS_LiftController_Lamp_Highlight", Lifted(color, ULS_ControllerPalette.LampHighlightLift));

    internal readonly struct ControllerIndicators
    {
        internal readonly Material bandHalo;
        internal readonly Material bandCore;
        internal readonly Material lampHalo;
        internal readonly Material lampFace;
        internal readonly Material lampHighlight;

        internal ControllerIndicators(Material bandHalo, Material bandCore, Material lampHalo, Material lampFace,
            Material lampHighlight)
        {
            this.bandHalo = bandHalo;
            this.bandCore = bandCore;
            this.lampHalo = lampHalo;
            this.lampFace = lampFace;
            this.lampHighlight = lampHighlight;
        }

        internal bool HasBand => bandCore != null;

        internal bool HasLamp => lampFace != null;

        internal bool Any => HasBand || HasLamp;
    }

    internal static ControllerIndicators ControllerIndicatorsManualLit { get; }

    private static ControllerIndicators[] autoIdle = Array.Empty<ControllerIndicators>();
    private static ControllerIndicators[] autoLit = Array.Empty<ControllerIndicators>();
    private static ControllerIndicators[] autoLitSoft = Array.Empty<ControllerIndicators>();

    internal static ControllerIndicators AutoIdle(int slot)
    {
        EnsureSlot(slot);
        return autoIdle[slot];
    }

    internal static ControllerIndicators AutoLit(int slot)
    {
        EnsureSlot(slot);
        return autoLit[slot];
    }

    internal static ControllerIndicators AutoLitSoft(int slot)
    {
        EnsureSlot(slot);
        return autoLitSoft[slot];
    }

    private static void EnsureSlot(int slot)
    {
        while (autoIdle.Length <= slot)
        {
            int i = autoIdle.Length;
            Array.Resize(ref autoIdle, i + 1);
            Array.Resize(ref autoLit, i + 1);
            Array.Resize(ref autoLitSoft, i + 1);
            Color color = ULS_TargetColors.ColorOfSlot(i);
            Material lampHalo = LampHalo(color);
            Material lampFace = LampFace(color);
            Material lampHighlight = LampHighlight(color);
            autoIdle[i] = new ControllerIndicators(null, Overlay("ULS_LiftController_Band_Core", BandIdle(color)),
                null, null, null);
            autoLit[i] = new ControllerIndicators(Overlay("ULS_LiftController_Band_Halo", color),
                Overlay("ULS_LiftController_Band_Core", Lifted(color, ULS_ControllerPalette.BandCoreLift)), lampHalo, lampFace, lampHighlight);
            autoLitSoft[i] = new ControllerIndicators(Overlay("ULS_LiftController_Band_Halo3D", color),
                Overlay("ULS_LiftController_Band_Core", color), lampHalo, lampFace, lampHighlight);
        }
    }

    internal static Material WaterDeckApron { get; }

    private static readonly string[] WaterDeckSideSuffixes = { "Manual", "Auto", "Manual_Space", "Auto_Space" };

    internal static int WaterDeckSideIndex(bool auto, bool space)
    {
        return (auto ? 1 : 0) + (space ? 2 : 0);
    }

    internal static Material[] WaterDeckSide { get; }

    internal static Material[] WaterDeckSideSeam { get; }

    internal static Material WaterDeckSeamCap { get; }

    internal static Texture2D ControllerFrameBlueprintTexture { get; }

    internal static Material AtRestQueue(Material source)
    {
        if (source.renderQueue == RestQueue)
        {
            return source;
        }

        if (!MaterialPool.TryGetRequestForMat(source, out MaterialRequest request))
        {
            throw new InvalidOperationException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Visual_Materials_MissingMaterialPoolRequest", source.name));
        }

        request.renderQueue = RestQueue;
        return MaterialPool.MatFrom(request);
    }

    internal static bool InControllerQueues(Material material)
    {
        int queue = material.renderQueue;
        int late = ShaderDatabase.Transparent.renderQueue;
        return queue >= RestQueue && queue <= RestCoverQueue || queue >= late && queue <= late + RestQueueSpan;
    }

    internal static int ControllerRank(Material material)
    {
        int queue = material.renderQueue;
        if (queue >= RestQueue && queue <= RestCoverQueue)
        {
            return queue - RestQueue;
        }

        return Math.Clamp(queue - ShaderDatabase.Transparent.renderQueue, 0, RestQueueSpan);
    }
}
