namespace Universal_Lift_Structure;

public partial class UniversalLiftStructureSettings : ModSettings
{
    public bool showLiftOverview;
    public bool hideControllerWhenLowered;

    public bool liftAnimation = true;
    public bool hideLiftIndicator;
    public bool liftDust = true;
    public bool liftSound = true;

    public ULS_LiftControlMode liftControlMode = ULS_LiftControlMode.Operator;

    public bool liftPowerWithoutDrive;

    public const float LiftDurationScaleMin = 0.1f;
    public const float TrayLiftSlowdownPerTrayMin = 0f;
    public const int TraySwitchTicksPerTrayMin = 0;
    public const float LiftDurationScaleMax = 5f;
    public const float TrayLiftSlowdownPerTrayMax = 0.5f;
    public const int TraySwitchTicksPerTrayMax = 600;
    public const float LiftDurationScaleDefault = 1f;
    public const float TrayLiftSlowdownPerTrayDefault = 0.10f;
    public const int TraySwitchTicksPerTrayDefault = 120;

    public float liftDurationScale = LiftDurationScaleDefault;
    public float trayLiftSlowdownPerTray = TrayLiftSlowdownPerTrayDefault;
    public int traySwitchTicksPerTray = TraySwitchTicksPerTrayDefault;

    public const int AutoGroupCheckIntervalTicksMin = 1;
    public const int AutoGroupCheckIntervalTicksMax = 300;
    public const int AutoGroupCheckIntervalTicksDefault = 15;
    public int detectCheckIntervalTicks = AutoGroupCheckIntervalTicksDefault;

    public const int AutoGroupPassThroughPercentMin = 0;
    public const int AutoGroupPassThroughPercentMax = 100;
    public const int AutoGroupPassThroughPercentDefault = 50;
    public int liftPassThroughPercent = AutoGroupPassThroughPercentDefault;

    public bool liftControllerDamageImmune;

    public bool enemiesIgnoreLiftConsole;

    public bool confirmLowerRoofCollapse = true;

    public bool allowLowerNonDestroyable;

    public bool lowerStructures = true;
    public bool lowerNonEdifice = true;
    public bool lowerPawns = true;
    public bool lowerCorpses = true;
    public bool lowerItems = true;

    public bool lowerPlants = true;

    public bool lowerOther = true;

    public bool lowerConduitLayer;

    public bool liftButtonOnStructures = true;
    public bool liftButtonOnNonEdifice = true;
    public bool liftButtonOnConduitLayer = true;
    public bool liftButtonOnPawns;
    public bool liftButtonOnCorpses = true;
    public bool liftButtonOnItems = true;
    public bool liftButtonOnPlants = true;

    public bool tickLoweredContents = true;

    public bool requireOverhangSupport = true;

    public bool requireWaterDeckSupport = true;

    public bool wellBlocksShots = true;

    public bool liftsInterruptEnemyPathing;

    public const ULS_GroupLabelStyle OverlayLabelOverviewDefault = ULS_GroupLabelStyle.Short;
    public const ULS_GroupLabelStyle OverlayLabelSelectedDefault = ULS_GroupLabelStyle.Full;
    public const ULS_GroupLabelStyle OverlayLabelPlacingDefault = ULS_GroupLabelStyle.None;
    public const ULS_OverlayWhen OverlayCellMarkDefault = ULS_OverlayWhen.Overview;
    public const ULS_OverlayWhen OverlayScanRangeDefault = ULS_OverlayWhen.Overview | ULS_OverlayWhen.Selected;
    public const ULS_OverlayWhen OverlayGhostsDefault =
        ULS_OverlayWhen.Overview | ULS_OverlayWhen.Selected | ULS_OverlayWhen.Placing;
    public const ULS_OverlayWhen OverlayProblemCellsDefault = ULS_OverlayWhen.Selected;
    public const ULS_OverlayWhen OverlayOverhangStripesDefault = ULS_OverlayWhen.Selected;
    public const ULS_OverlayWhen OverlayLinkedRangeDefault = ULS_OverlayWhen.Selected | ULS_OverlayWhen.Placing;
    public const ULS_OverlayWhen OverlayPowerRangeDefault = ULS_OverlayWhen.Selected | ULS_OverlayWhen.Placing;

    public ULS_GroupLabelStyle overlayLabelOverview = OverlayLabelOverviewDefault;
    public ULS_GroupLabelStyle overlayLabelSelected = OverlayLabelSelectedDefault;
    public ULS_GroupLabelStyle overlayLabelPlacing = OverlayLabelPlacingDefault;
    public ULS_OverlayWhen overlayCellMark = OverlayCellMarkDefault;

    public bool overlayGroupOutline = true;

    public bool overlayMergePreview = true;

    public bool overlayScanRangePreview = true;

    public bool overlayRaiseHoldPreview = true;
    public ULS_OverlayWhen overlayScanRange = OverlayScanRangeDefault;
    public ULS_OverlayWhen overlayGhosts = OverlayGhostsDefault;
    public ULS_OverlayWhen overlayProblemCells = OverlayProblemCellsDefault;
    public ULS_OverlayWhen overlayOverhangStripes = OverlayOverhangStripesDefault;

    public ULS_OverlayWhen overlayLinkedRange = OverlayLinkedRangeDefault;
    public ULS_OverlayWhen overlayPowerRange = OverlayPowerRangeDefault;

    public bool overlayCarryPreview = true;

    public bool overlayPowerLink = true;

    public List<ULS_PawnFilter> pawnFilters = new();
    public string doorDefaultPawnFilter = ULS_PawnFilters.NonHostileUid;
    public string detectRaiseDefaultPawnFilter = ULS_PawnFilters.ThreatUid;
    public string detectLowerDefaultPawnFilter = ULS_PawnFilters.PlayerFactionUid;

    public override void ExposeData()
    {
        base.ExposeData();
        ReadLegacyDefaults(out bool liftSoundDefault, out bool pawnsCorpsesItemsDefault);

        Scribe_Values.Look(ref showLiftOverview, "showLiftOverview");
        Scribe_Values.Look(ref hideControllerWhenLowered, "hideControllerWhenStored");
        Scribe_Values.Look(ref liftAnimation, "liftAnimation", true);
        Scribe_Values.Look(ref hideLiftIndicator, "hideLiftIndicator", !liftAnimation);
        Scribe_Values.Look(ref liftDust, "liftDust", true);
        Scribe_Values.Look(ref liftSound, "liftSound", liftSoundDefault);
        string modeName = Scribe.mode == LoadSaveMode.Saving ? liftControlMode.ToString() : null;
        Scribe_Values.Look(ref modeName, "liftControlMode");
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            liftControlMode = ParseLiftControlMode(modeName);
        }
        Scribe_Values.Look(ref liftDurationScale, "liftDurationScale", LiftDurationScaleDefault);
        Scribe_Values.Look(ref trayLiftSlowdownPerTray, "trayLiftSlowdownPerTray", TrayLiftSlowdownPerTrayDefault);
        Scribe_Values.Look(ref traySwitchTicksPerTray, "traySwitchTicksPerTray", TraySwitchTicksPerTrayDefault);
        Scribe_Values.Look(ref detectCheckIntervalTicks, "autoGroupCheckIntervalTicks",
            AutoGroupCheckIntervalTicksDefault);
        Scribe_Values.Look(ref liftPassThroughPercent, "autoGroupPassThroughPercent",
            AutoGroupPassThroughPercentDefault);
        Scribe_Values.Look(ref liftControllerDamageImmune, "enemiesIgnoreLiftController");
        Scribe_Values.Look(ref enemiesIgnoreLiftConsole, "enemiesIgnoreLiftConsole");
        Scribe_Values.Look(ref confirmLowerRoofCollapse, "confirmLowerRoofCollapse", true);
        Scribe_Values.Look(ref allowLowerNonDestroyable, "allowLowerNonDestroyable");
        Scribe_Values.Look(ref lowerStructures, "lowerStructures", true);
        Scribe_Values.Look(ref lowerNonEdifice, "lowerNonEdifice", true);
        Scribe_Values.Look(ref lowerPawns, "lowerPawns", pawnsCorpsesItemsDefault);
        Scribe_Values.Look(ref lowerCorpses, "lowerCorpses", pawnsCorpsesItemsDefault);
        Scribe_Values.Look(ref lowerItems, "lowerItems", pawnsCorpsesItemsDefault);
        Scribe_Values.Look(ref lowerPlants, "lowerPlants", true);
        Scribe_Values.Look(ref lowerOther, "lowerOther", true);
        Scribe_Values.Look(ref lowerConduitLayer, "lowerConduitLayer");
        Scribe_Values.Look(ref liftButtonOnStructures, "liftButtonOnStructures", true);
        Scribe_Values.Look(ref liftButtonOnNonEdifice, "liftButtonOnNonEdifice", true);
        Scribe_Values.Look(ref liftButtonOnConduitLayer, "liftButtonOnConduitLayer", true);
        Scribe_Values.Look(ref liftButtonOnPawns, "liftButtonOnPawns");
        Scribe_Values.Look(ref liftButtonOnCorpses, "liftButtonOnCorpses", true);
        Scribe_Values.Look(ref liftButtonOnItems, "liftButtonOnItems", true);
        Scribe_Values.Look(ref liftButtonOnPlants, "liftButtonOnPlants", true);
        Scribe_Values.Look(ref tickLoweredContents, "tickLoweredContents", true);
        Scribe_Values.Look(ref requireOverhangSupport, "requireOverhangSupport", true);
        Scribe_Values.Look(ref requireWaterDeckSupport, "requireWaterDeckSupport", true);
        Scribe_Values.Look(ref wellBlocksShots, "wellBlocksShots", true);
        Scribe_Values.Look(ref liftsInterruptEnemyPathing, "liftsInterruptEnemyPathing", false);
        Scribe_Values.Look(ref liftPowerWithoutDrive, "liftPowerWithoutDrive", false);
        Scribe_Values.Look(ref overlayLabelOverview, "overlayLabelOverview", OverlayLabelOverviewDefault);
        Scribe_Values.Look(ref overlayLabelSelected, "overlayLabelSelected", OverlayLabelSelectedDefault);
        Scribe_Values.Look(ref overlayLabelPlacing, "overlayLabelPlacing", OverlayLabelPlacingDefault);
        Scribe_Values.Look(ref overlayCellMark, "overlayCellMark", OverlayCellMarkDefault);
        Scribe_Values.Look(ref overlayGroupOutline, "overlayGroupOutline", true);
        Scribe_Values.Look(ref overlayMergePreview, "overlayMergePreview", true);
        Scribe_Values.Look(ref overlayScanRangePreview, "overlayScanRangePreview", true);
        Scribe_Values.Look(ref overlayRaiseHoldPreview, "overlayRaiseHoldPreview", true);
        Scribe_Values.Look(ref overlayScanRange, "overlayScanRange", OverlayScanRangeDefault);
        Scribe_Values.Look(ref overlayGhosts, "overlayGhosts", OverlayGhostsDefault);
        Scribe_Values.Look(ref overlayProblemCells, "overlayProblemCells", OverlayProblemCellsDefault);
        Scribe_Values.Look(ref overlayOverhangStripes, "overlayOverhangStripes", OverlayOverhangStripesDefault);
        Scribe_Values.Look(ref overlayLinkedRange, "overlayLinkedRange", OverlayLinkedRangeDefault);
        Scribe_Values.Look(ref overlayPowerRange, "overlayPowerRange", OverlayPowerRangeDefault);
        Scribe_Values.Look(ref overlayCarryPreview, "overlayCarryPreview", true);
        Scribe_Values.Look(ref overlayPowerLink, "overlayPowerLink", true);
        Scribe_Collections.Look(ref pawnFilters, "pawnFilters", LookMode.Deep);
        Scribe_Values.Look(ref doorDefaultPawnFilter, "doorDefaultPawnFilter", ULS_PawnFilters.NonHostileUid);
        Scribe_Values.Look(ref detectRaiseDefaultPawnFilter, "detectRaiseDefaultPawnFilter", ULS_PawnFilters.ThreatUid);
        Scribe_Values.Look(ref detectLowerDefaultPawnFilter, "detectLowerDefaultPawnFilter", ULS_PawnFilters.PlayerFactionUid);

        if (Scribe.mode is LoadSaveMode.PostLoadInit)
        {
            detectCheckIntervalTicks = Math.Clamp(detectCheckIntervalTicks,
                AutoGroupCheckIntervalTicksMin, AutoGroupCheckIntervalTicksMax);
            liftPassThroughPercent = Math.Clamp(liftPassThroughPercent,
                AutoGroupPassThroughPercentMin, AutoGroupPassThroughPercentMax);
            liftDurationScale = Math.Clamp(liftDurationScale, LiftDurationScaleMin, LiftDurationScaleMax);
            trayLiftSlowdownPerTray = Math.Clamp(trayLiftSlowdownPerTray, TrayLiftSlowdownPerTrayMin, TrayLiftSlowdownPerTrayMax);
            traySwitchTicksPerTray = Math.Clamp(traySwitchTicksPerTray, TraySwitchTicksPerTrayMin, TraySwitchTicksPerTrayMax);

            pawnFilters ??= new();
            int dropped = pawnFilters.RemoveAll(f => f == null || f.uid.NullOrEmpty());
            if (dropped > 0)
            {
                ULS_LogText.Report("ULS_Log_Error_Save_Settings_FilterMissingUid", dropped);
            }

            doorDefaultPawnFilter = ValidDefault(doorDefaultPawnFilter, ULS_PawnFilters.NonHostileUid, ULS_LogText.Term("ULS_Gizmo_AutoGroup_Mode_Door"));
            detectRaiseDefaultPawnFilter = ValidDefault(detectRaiseDefaultPawnFilter, ULS_PawnFilters.ThreatUid, ULS_LogText.Term("ULS_Gizmo_AutoGroup_Mode_DetectRaise"));
            detectLowerDefaultPawnFilter = ValidDefault(detectLowerDefaultPawnFilter, ULS_PawnFilters.PlayerFactionUid, ULS_LogText.Term("ULS_Gizmo_AutoGroup_Mode_DetectLower"));
        }
    }

    private string ValidDefault(string uid, string fallback, ULS_LogText.Part kindLabel)
    {
        if (uid is ULS_PawnFilters.PlayerFactionUid or ULS_PawnFilters.NonHostileUid or ULS_PawnFilters.ThreatUid
            or ULS_PawnFilters.AnyUid)
        {
            return uid;
        }

        foreach (ULS_PawnFilter filter in pawnFilters)
        {
            if (filter.uid == uid)
            {
                return uid;
            }
        }

        ULS_LogText.Report("ULS_Log_Warning_Save_Settings_DefaultFilterMissing", kindLabel, uid, fallback);
        return fallback;
    }

    internal bool StoresCategory(ULS_LoweringCategory category) => category switch
    {
        ULS_LoweringCategory.None => false,
        ULS_LoweringCategory.Structure => lowerStructures,
        ULS_LoweringCategory.NonEdifice => lowerNonEdifice,
        ULS_LoweringCategory.ConduitLayer => lowerConduitLayer,
        ULS_LoweringCategory.Pawn => lowerPawns,
        ULS_LoweringCategory.Corpse => lowerCorpses,
        ULS_LoweringCategory.Item => lowerItems,
        ULS_LoweringCategory.Plant => lowerPlants,
        ULS_LoweringCategory.Other => lowerOther,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null)
    };

    internal bool ShowsLiftButton(ULS_LoweringCategory category) => category switch
    {
        ULS_LoweringCategory.None or ULS_LoweringCategory.Other => false,
        ULS_LoweringCategory.Structure => liftButtonOnStructures,
        ULS_LoweringCategory.NonEdifice => liftButtonOnNonEdifice,
        ULS_LoweringCategory.ConduitLayer => liftButtonOnConduitLayer,
        ULS_LoweringCategory.Pawn => liftButtonOnPawns,
        ULS_LoweringCategory.Corpse => liftButtonOnCorpses,
        ULS_LoweringCategory.Item => liftButtonOnItems,
        ULS_LoweringCategory.Plant => liftButtonOnPlants,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null)
    };

    public void ResetToDefault()
    {
        liftControlMode = ULS_LiftControlMode.Operator;

        liftControllerDamageImmune = false;
        enemiesIgnoreLiftConsole = false;
        confirmLowerRoofCollapse = true;
        allowLowerNonDestroyable = false;
        lowerStructures = true;
        lowerNonEdifice = true;
        lowerPawns = true;
        lowerCorpses = true;
        lowerItems = true;
        lowerPlants = true;
        lowerOther = true;
        lowerConduitLayer = false;
        liftButtonOnStructures = true;
        liftButtonOnNonEdifice = true;
        liftButtonOnConduitLayer = true;
        liftButtonOnPawns = false;
        liftButtonOnCorpses = true;
        liftButtonOnItems = true;
        liftButtonOnPlants = true;
        tickLoweredContents = true;
        requireOverhangSupport = true;
        requireWaterDeckSupport = true;
        wellBlocksShots = true;
        liftsInterruptEnemyPathing = false;
        liftPowerWithoutDrive = false;

        hideControllerWhenLowered = false;
        liftAnimation = true;
        hideLiftIndicator = false;
        liftDust = true;
        liftSound = true;

        overlayLabelOverview = OverlayLabelOverviewDefault;
        overlayLabelSelected = OverlayLabelSelectedDefault;
        overlayLabelPlacing = OverlayLabelPlacingDefault;
        overlayCellMark = OverlayCellMarkDefault;
        overlayGroupOutline = true;
        overlayMergePreview = true;
        overlayScanRangePreview = true;
        overlayRaiseHoldPreview = true;
        overlayScanRange = OverlayScanRangeDefault;
        overlayGhosts = OverlayGhostsDefault;
        overlayProblemCells = OverlayProblemCellsDefault;
        overlayOverhangStripes = OverlayOverhangStripesDefault;
        overlayLinkedRange = OverlayLinkedRangeDefault;
        overlayPowerRange = OverlayPowerRangeDefault;
        overlayCarryPreview = true;
        overlayPowerLink = true;

        liftDurationScale = LiftDurationScaleDefault;
        trayLiftSlowdownPerTray = TrayLiftSlowdownPerTrayDefault;
        traySwitchTicksPerTray = TraySwitchTicksPerTrayDefault;
        detectCheckIntervalTicks = AutoGroupCheckIntervalTicksDefault;
        liftPassThroughPercent = AutoGroupPassThroughPercentDefault;
    }
}
