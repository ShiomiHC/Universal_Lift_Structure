namespace Universal_Lift_Structure;

[Flags]
internal enum ULS_SettingsEffect
{
    None = 0,
    DirtyPathing = 1,
    InvalidateGizmoCaches = 2,
    RefreshControllerGraphics = 4,
    ApplyImmunity = 8,
    AuthorizePendingIntents = 16,
    RefreshLiftPresentation = 32,
    RebuildLoweredTickRosters = 64,
    RefreshPawnFilters = 128,
    RecomputePower = 256,
    RefreshTrayContents = 512,
    RescheduleDetectChecks = 1024,
    RefreshHeldCells = 2048
}

internal static class ULS_SettingsEffects
{
    public readonly struct Snapshot
    {
        public readonly ULS_LiftControlMode liftControlMode;
        public readonly bool liftControllerDamageImmune;
        public readonly bool enemiesIgnoreLiftConsole;
        public readonly bool hideControllerWhenLowered;
        public readonly bool liftAnimation;
        public readonly bool hideLiftIndicator;
        public readonly bool liftDust;
        public readonly int liftPassThroughPercent;
        public readonly bool confirmLowerRoofCollapse;
        public readonly bool allowLowerNonDestroyable;
        public readonly bool lowerStructures;
        public readonly bool lowerNonEdifice;
        public readonly bool lowerPawns;
        public readonly bool lowerCorpses;
        public readonly bool lowerItems;
        public readonly bool lowerPlants;
        public readonly bool lowerOther;
        public readonly bool lowerConduitLayer;
        public readonly bool liftButtonOnStructures;
        public readonly bool liftButtonOnNonEdifice;
        public readonly bool liftButtonOnConduitLayer;
        public readonly bool liftButtonOnPawns;
        public readonly bool liftButtonOnCorpses;
        public readonly bool liftButtonOnItems;
        public readonly bool liftButtonOnPlants;
        public readonly bool tickLoweredContents;
        public readonly bool requireOverhangSupport;
        public readonly bool requireWaterDeckSupport;
        public readonly bool wellBlocksShots;
        public readonly bool liftsInterruptEnemyPathing;
        public readonly bool showLiftOverview;
        public readonly bool liftSound;
        public readonly float liftDurationScale;
        public readonly float trayLiftSlowdownPerTray;
        public readonly int traySwitchTicksPerTray;
        public readonly int detectCheckIntervalTicks;
        public readonly bool liftPowerWithoutDrive;
        public readonly ULS_GroupLabelStyle overlayLabelOverview;
        public readonly ULS_GroupLabelStyle overlayLabelSelected;
        public readonly ULS_GroupLabelStyle overlayLabelPlacing;
        public readonly ULS_OverlayWhen overlayCellMark;
        public readonly bool overlayGroupOutline;
        public readonly bool overlayMergePreview;
        public readonly bool overlayScanRangePreview;
        public readonly bool overlayRaiseHoldPreview;
        public readonly ULS_OverlayWhen overlayScanRange;
        public readonly ULS_OverlayWhen overlayGhosts;
        public readonly ULS_OverlayWhen overlayProblemCells;
        public readonly ULS_OverlayWhen overlayOverhangStripes;
        public readonly ULS_OverlayWhen overlayLinkedRange;
        public readonly ULS_OverlayWhen overlayPowerRange;
        public readonly bool overlayCarryPreview;
        public readonly bool overlayPowerLink;
        public readonly int pawnFilterCount;
        public readonly string doorDefaultPawnFilter;
        public readonly string detectRaiseDefaultPawnFilter;
        public readonly string detectLowerDefaultPawnFilter;

        public Snapshot(UniversalLiftStructureSettings settings)
        {
            liftControlMode = settings.liftControlMode;
            liftControllerDamageImmune = settings.liftControllerDamageImmune;
            enemiesIgnoreLiftConsole = settings.enemiesIgnoreLiftConsole;
            hideControllerWhenLowered = settings.hideControllerWhenLowered;
            liftAnimation = settings.liftAnimation;
            hideLiftIndicator = settings.hideLiftIndicator;
            liftDust = settings.liftDust;
            liftPassThroughPercent = settings.liftPassThroughPercent;
            confirmLowerRoofCollapse = settings.confirmLowerRoofCollapse;
            allowLowerNonDestroyable = settings.allowLowerNonDestroyable;
            lowerStructures = settings.lowerStructures;
            lowerNonEdifice = settings.lowerNonEdifice;
            lowerPawns = settings.lowerPawns;
            lowerCorpses = settings.lowerCorpses;
            lowerItems = settings.lowerItems;
            lowerPlants = settings.lowerPlants;
            lowerOther = settings.lowerOther;
            lowerConduitLayer = settings.lowerConduitLayer;
            liftButtonOnStructures = settings.liftButtonOnStructures;
            liftButtonOnNonEdifice = settings.liftButtonOnNonEdifice;
            liftButtonOnConduitLayer = settings.liftButtonOnConduitLayer;
            liftButtonOnPawns = settings.liftButtonOnPawns;
            liftButtonOnCorpses = settings.liftButtonOnCorpses;
            liftButtonOnItems = settings.liftButtonOnItems;
            liftButtonOnPlants = settings.liftButtonOnPlants;
            tickLoweredContents = settings.tickLoweredContents;
            requireOverhangSupport = settings.requireOverhangSupport;
            requireWaterDeckSupport = settings.requireWaterDeckSupport;
            wellBlocksShots = settings.wellBlocksShots;
            liftsInterruptEnemyPathing = settings.liftsInterruptEnemyPathing;
            showLiftOverview = settings.showLiftOverview;
            liftSound = settings.liftSound;
            liftDurationScale = settings.liftDurationScale;
            trayLiftSlowdownPerTray = settings.trayLiftSlowdownPerTray;
            traySwitchTicksPerTray = settings.traySwitchTicksPerTray;
            detectCheckIntervalTicks = settings.detectCheckIntervalTicks;
            liftPowerWithoutDrive = settings.liftPowerWithoutDrive;
            overlayLabelOverview = settings.overlayLabelOverview;
            overlayLabelSelected = settings.overlayLabelSelected;
            overlayLabelPlacing = settings.overlayLabelPlacing;
            overlayCellMark = settings.overlayCellMark;
            overlayGroupOutline = settings.overlayGroupOutline;
            overlayMergePreview = settings.overlayMergePreview;
            overlayScanRangePreview = settings.overlayScanRangePreview;
            overlayRaiseHoldPreview = settings.overlayRaiseHoldPreview;
            overlayScanRange = settings.overlayScanRange;
            overlayGhosts = settings.overlayGhosts;
            overlayProblemCells = settings.overlayProblemCells;
            overlayOverhangStripes = settings.overlayOverhangStripes;
            overlayLinkedRange = settings.overlayLinkedRange;
            overlayPowerRange = settings.overlayPowerRange;
            overlayCarryPreview = settings.overlayCarryPreview;
            overlayPowerLink = settings.overlayPowerLink;
            pawnFilterCount = settings.pawnFilters?.Count ?? 0;
            doorDefaultPawnFilter = settings.doorDefaultPawnFilter;
            detectRaiseDefaultPawnFilter = settings.detectRaiseDefaultPawnFilter;
            detectLowerDefaultPawnFilter = settings.detectLowerDefaultPawnFilter;
        }

        public static Snapshot Capture(UniversalLiftStructureSettings settings)
        {
            return new Snapshot(settings);
        }
    }

    private static readonly (string name, Func<Snapshot, object> read, ULS_SettingsEffect effects)[] Table =
    {
        ("liftControlMode", s => s.liftControlMode,
            ULS_SettingsEffect.AuthorizePendingIntents | ULS_SettingsEffect.InvalidateGizmoCaches),
        ("liftControllerDamageImmune", s => s.liftControllerDamageImmune, ULS_SettingsEffect.ApplyImmunity),
        ("enemiesIgnoreLiftConsole", s => s.enemiesIgnoreLiftConsole, ULS_SettingsEffect.ApplyImmunity),
        ("hideControllerWhenLowered", s => s.hideControllerWhenLowered,
            ULS_SettingsEffect.RefreshControllerGraphics),
        ("liftAnimation", s => s.liftAnimation, ULS_SettingsEffect.RefreshLiftPresentation),
        ("hideLiftIndicator", s => s.hideLiftIndicator, ULS_SettingsEffect.None),
        ("liftDust", s => s.liftDust, ULS_SettingsEffect.None),
        ("liftPassThroughPercent", s => s.liftPassThroughPercent, ULS_SettingsEffect.DirtyPathing),
        ("confirmLowerRoofCollapse", s => s.confirmLowerRoofCollapse, ULS_SettingsEffect.None),
        ("allowLowerNonDestroyable", s => s.allowLowerNonDestroyable, ULS_SettingsEffect.InvalidateGizmoCaches),
        ("lowerStructures", s => s.lowerStructures,
            ULS_SettingsEffect.InvalidateGizmoCaches | ULS_SettingsEffect.RefreshTrayContents |
            ULS_SettingsEffect.RefreshHeldCells | ULS_SettingsEffect.DirtyPathing),
        ("lowerNonEdifice", s => s.lowerNonEdifice,
            ULS_SettingsEffect.InvalidateGizmoCaches | ULS_SettingsEffect.RefreshTrayContents | ULS_SettingsEffect.DirtyPathing),
        ("lowerPawns", s => s.lowerPawns,
            ULS_SettingsEffect.InvalidateGizmoCaches | ULS_SettingsEffect.RefreshTrayContents | ULS_SettingsEffect.DirtyPathing),
        ("lowerCorpses", s => s.lowerCorpses,
            ULS_SettingsEffect.InvalidateGizmoCaches | ULS_SettingsEffect.RefreshTrayContents),
        ("lowerItems", s => s.lowerItems,
            ULS_SettingsEffect.InvalidateGizmoCaches | ULS_SettingsEffect.RefreshTrayContents),
        ("lowerPlants", s => s.lowerPlants,
            ULS_SettingsEffect.InvalidateGizmoCaches | ULS_SettingsEffect.RefreshTrayContents),
        ("lowerOther", s => s.lowerOther,
            ULS_SettingsEffect.InvalidateGizmoCaches | ULS_SettingsEffect.RefreshTrayContents),
        ("lowerConduitLayer", s => s.lowerConduitLayer,
            ULS_SettingsEffect.InvalidateGizmoCaches | ULS_SettingsEffect.RefreshTrayContents |
            ULS_SettingsEffect.RefreshHeldCells | ULS_SettingsEffect.DirtyPathing),
        ("liftButtonOnStructures", s => s.liftButtonOnStructures, ULS_SettingsEffect.None),
        ("liftButtonOnNonEdifice", s => s.liftButtonOnNonEdifice, ULS_SettingsEffect.None),
        ("liftButtonOnConduitLayer", s => s.liftButtonOnConduitLayer, ULS_SettingsEffect.None),
        ("liftButtonOnPawns", s => s.liftButtonOnPawns, ULS_SettingsEffect.None),
        ("liftButtonOnCorpses", s => s.liftButtonOnCorpses, ULS_SettingsEffect.None),
        ("liftButtonOnItems", s => s.liftButtonOnItems, ULS_SettingsEffect.None),
        ("liftButtonOnPlants", s => s.liftButtonOnPlants, ULS_SettingsEffect.None),
        ("tickLoweredContents", s => s.tickLoweredContents, ULS_SettingsEffect.RebuildLoweredTickRosters),
        ("requireOverhangSupport", s => s.requireOverhangSupport, ULS_SettingsEffect.InvalidateGizmoCaches),
        ("requireWaterDeckSupport", s => s.requireWaterDeckSupport, ULS_SettingsEffect.InvalidateGizmoCaches),
        ("wellBlocksShots", s => s.wellBlocksShots, ULS_SettingsEffect.None),
        ("liftsInterruptEnemyPathing", s => s.liftsInterruptEnemyPathing, ULS_SettingsEffect.None),
        ("showLiftOverview", s => s.showLiftOverview, ULS_SettingsEffect.None),
        ("liftSound", s => s.liftSound, ULS_SettingsEffect.None),
        ("liftDurationScale", s => s.liftDurationScale, ULS_SettingsEffect.DirtyPathing),
        ("trayLiftSlowdownPerTray", s => s.trayLiftSlowdownPerTray, ULS_SettingsEffect.DirtyPathing),
        ("traySwitchTicksPerTray", s => s.traySwitchTicksPerTray, ULS_SettingsEffect.None),
        ("detectCheckIntervalTicks", s => s.detectCheckIntervalTicks, ULS_SettingsEffect.RescheduleDetectChecks),
        ("liftPowerWithoutDrive", s => s.liftPowerWithoutDrive, ULS_SettingsEffect.RecomputePower),
        ("overlayLabelOverview", s => s.overlayLabelOverview, ULS_SettingsEffect.None),
        ("overlayLabelSelected", s => s.overlayLabelSelected, ULS_SettingsEffect.None),
        ("overlayLabelPlacing", s => s.overlayLabelPlacing, ULS_SettingsEffect.None),
        ("overlayCellMark", s => s.overlayCellMark, ULS_SettingsEffect.None),
        ("overlayGroupOutline", s => s.overlayGroupOutline, ULS_SettingsEffect.None),
        ("overlayMergePreview", s => s.overlayMergePreview, ULS_SettingsEffect.None),
        ("overlayScanRangePreview", s => s.overlayScanRangePreview, ULS_SettingsEffect.None),
        ("overlayRaiseHoldPreview", s => s.overlayRaiseHoldPreview, ULS_SettingsEffect.None),
        ("overlayScanRange", s => s.overlayScanRange, ULS_SettingsEffect.None),
        ("overlayGhosts", s => s.overlayGhosts, ULS_SettingsEffect.None),
        ("overlayProblemCells", s => s.overlayProblemCells, ULS_SettingsEffect.None),
        ("overlayOverhangStripes", s => s.overlayOverhangStripes, ULS_SettingsEffect.None),
        ("overlayLinkedRange", s => s.overlayLinkedRange, ULS_SettingsEffect.None),
        ("overlayPowerRange", s => s.overlayPowerRange, ULS_SettingsEffect.None),
        ("overlayCarryPreview", s => s.overlayCarryPreview, ULS_SettingsEffect.None),
        ("overlayPowerLink", s => s.overlayPowerLink, ULS_SettingsEffect.None),
        ("pawnFilters", s => s.pawnFilterCount, ULS_SettingsEffect.None),
        ("doorDefaultPawnFilter", s => s.doorDefaultPawnFilter, ULS_SettingsEffect.RefreshPawnFilters),
        ("detectRaiseDefaultPawnFilter", s => s.detectRaiseDefaultPawnFilter, ULS_SettingsEffect.RefreshPawnFilters),
        ("detectLowerDefaultPawnFilter", s => s.detectLowerDefaultPawnFilter, ULS_SettingsEffect.RefreshPawnFilters)
    };

    internal static int Epoch { get; private set; }

    private static IReadOnlyList<Map> LoadedMaps => (IReadOnlyList<Map>)Find.Maps ?? Array.Empty<Map>();

    public static ULS_SettingsEffect Apply(in Snapshot before, UniversalLiftStructureSettings after)
    {
        Snapshot afterSnap = Snapshot.Capture(after);
        ULS_SettingsEffect combined = ULS_SettingsEffect.None;
        bool changed = false;
        for (int i = 0; i < Table.Length; i++)
        {
            if (!Equals(Table[i].read(before), Table[i].read(afterSnap)))
            {
                combined |= Table[i].effects;
                changed = true;
            }
        }

        if (changed)
        {
            Epoch++;
        }

        if ((combined & ULS_SettingsEffect.RefreshTrayContents) != 0 ||
            before.liftPassThroughPercent != after.liftPassThroughPercent)
        {
            InvalidatePassageForAllControllers(
                before.lowerPawns != after.lowerPawns || before.lowerNonEdifice != after.lowerNonEdifice ||
                before.lowerStructures != after.lowerStructures || before.lowerConduitLayer != after.lowerConduitLayer);
        }

        if ((combined & ULS_SettingsEffect.ApplyImmunity) != 0)
        {
            ULS_DefAdjuster.ApplyImmunity(after.liftControllerDamageImmune, after.enemiesIgnoreLiftConsole);
        }

        if ((combined & ULS_SettingsEffect.AuthorizePendingIntents) != 0 &&
            after.liftControlMode == ULS_LiftControlMode.Remote)
        {
            AuthorizePendingIntentsForAllMaps();
        }

        if ((combined & ULS_SettingsEffect.DirtyPathing) != 0)
        {
            DirtyPathingForAllControllers();
        }

        if ((combined & ULS_SettingsEffect.InvalidateGizmoCaches) != 0)
        {
            InvalidateGizmoCachesForAllControllers();
        }

        if ((combined & ULS_SettingsEffect.RefreshControllerGraphics) != 0)
        {
            RefreshAllControllerGraphics();
        }

        bool animationChanged = before.liftAnimation != after.liftAnimation && ULS_LiftPresentation.groupDrawPatched;
        bool trayChanged = (combined & ULS_SettingsEffect.RefreshTrayContents) != 0;
        if (animationChanged || trayChanged)
        {
            foreach (Map map in LoadedMaps)
            {
                if (animationChanged && ULS_LiftPresentation.AllowsAnimation(map))
                {
                    RefreshLiftPresentation(map);
                }
                else if (trayChanged)
                {
                    map.GetComponent<ULS_ControllerGroupMapComponent>()?.RenderView.RefreshTrayContentPresentation(
                        (combined & ULS_SettingsEffect.RefreshHeldCells) != 0);
                }
            }
        }

        if ((combined & ULS_SettingsEffect.RebuildLoweredTickRosters) != 0)
        {
            RebuildLoweredTickRosters();
        }

        if ((combined & ULS_SettingsEffect.RecomputePower) != 0)
        {
            ULS_PowerSupplyMapComponent.MarkTopologyDirtyOnAllMaps();
        }

        if ((combined & ULS_SettingsEffect.RefreshPawnFilters) != 0)
        {
            ULS_PawnFilters.NotifyChanged();
        }

        if ((combined & ULS_SettingsEffect.RescheduleDetectChecks) != 0)
        {
            RescheduleDetectChecksForAllMaps();
        }

        return combined;
    }

    public static ULS_SettingsEffect Mutate(Action<UniversalLiftStructureSettings> change)
    {
        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        Snapshot before = Snapshot.Capture(settings);
        change(settings);
        return Apply(in before, settings);
    }

    private static void RefreshAllControllerGraphics()
    {
        IReadOnlyList<Map> maps = LoadedMaps;
        foreach (Map map in maps)
        {
            var groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
            if (groupComp == null)
            {
                continue;
            }

            foreach (var controller in groupComp.GetAllControllers())
            {
                if (controller is not { Spawned: true })
                {
                    continue;
                }

                if (!ULS_ControllerHideHelper.PresentsNotRaised(controller))
                {
                    continue;
                }

                groupComp.Dirty.Hide(controller);
            }
        }
    }

    internal static void RefreshLiftPresentationForAllMaps()
    {
        foreach (Map map in LoadedMaps)
        {
            RefreshLiftPresentation(map);
        }
    }

    internal static void RefreshLiftPresentation(Map map)
    {
        map.GetComponent<ULS_ControllerGroupMapComponent>()?.RenderView.RefreshLiftPresentation();
    }

    private static void RebuildLoweredTickRosters()
    {
        IReadOnlyList<Map> maps = LoadedMaps;
        for (int i = 0; i < maps.Count; i++)
        {
            maps[i].GetComponent<ULS_LoweredTickMapComponent>()?.RebuildAll();
        }
    }

    private static void InvalidatePassageForAllControllers(bool coverageChanged)
    {
        foreach (Map map in LoadedMaps)
        {
            if (map.GetComponent<ULS_ControllerGroupMapComponent>() is not { } groups)
            {
                continue;
            }

            foreach (Building_LiftController controller in groups.GetAllControllers())
            {
                if (coverageChanged)
                {
                    controller.RefreshPassageFacts();
                }

                controller.InvalidatePassage();
            }
        }
    }

    private static void DirtyPathingForAllControllers()
    {
        IReadOnlyList<Map> maps = LoadedMaps;
        for (int i = 0; i < maps.Count; i++)
        {
            Map map = maps[i];
            ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
            if (groupComp == null)
            {
                continue;
            }

            foreach (Building_LiftController controller in groupComp.GetAllControllers())
            {
                ULS_AutoGroupPathing.DirtyPathingForController(map, controller);
            }

            ULS_AutoGroupPathing.ClearReachability(map);
        }
    }

    internal static void InvalidateGizmoCachesForAllControllers()
    {
        IReadOnlyList<Map> maps = LoadedMaps;
        for (int i = 0; i < maps.Count; i++)
        {
            ULS_ControllerGroupMapComponent groupComp =
                maps[i].GetComponent<ULS_ControllerGroupMapComponent>();
            if (groupComp == null)
            {
                continue;
            }

            foreach (Building_LiftController controller in groupComp.GetAllControllers())
            {
                controller.InvalidateGizmoCache();
            }
        }
    }

    private static void RescheduleDetectChecksForAllMaps()
    {
        int interval = ULS_AutoGroupUtility.ReadAutoGroupIntervalTicks();
        foreach (Map map in LoadedMaps)
        {
            map.GetComponent<ULS_AutoGroupMapComponent>()?.RescheduleDetectChecks(interval);
        }
    }

    private static void AuthorizePendingIntentsForAllMaps()
    {
        foreach (Map map in LoadedMaps)
        {
            map.GetComponent<ULS_ControllerGroupMapComponent>()?.Intents.AuthorizePendingIntents();
        }
    }

}
