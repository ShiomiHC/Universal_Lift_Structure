namespace Universal_Lift_Structure;

public static class ULS_DefAdjuster
{
    internal static void CheckTrayExpansion()
    {
        foreach (ThingDef def in ControllerDefs())
        {
            if (def.GetModExtension<ULS_TrayExpansionExtension>() == null)
                ULS_LogText.Report("ULS_Log_Error_Gameplay_TrayExpansion_MissingExtension", def.defName);
        }
    }

    private static IEnumerable<ThingDef> ControllerDefs()
    {
        foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            if (Building_LiftController.IsControllerDef(def))
            {
                yield return def;
            }
        }
    }

    public static void InjectWaterOrBridgeableAffordance()
    {
        TerrainAffordanceDef target = ULS_TerrainAffordanceDefOf.ULS_WaterOrBridgeable;
        foreach (TerrainDef def in DefDatabase<TerrainDef>.AllDefsListForReading)
        {
            if (def.exposesToVacuum || def.affordances.Contains(target))
            {
                continue;
            }

            if (def.IsWater || def.bridge || def.affordances.Contains(TerrainAffordanceDefOf.Bridgeable))
            {
                def.affordances.Add(target);
            }
        }
    }

    public static void ApplyImmunity(bool protectController, bool protectConsole)
    {
        foreach (ThingDef def in ControllerDefs())
        {
            ApplyToDef(def, !protectController);
        }

        ApplyToDef(ULS_ThingDefOf.ULS_LiftConsole, !(protectController && protectConsole));
        if (Current.Game != null)
        {
            foreach (Map map in Find.Maps)
            {
                ULS_ControllerContainerMapComponent.For(map)?.RefreshRepairs();
            }
        }
    }

    private static void ApplyToDef(ThingDef def, bool useHitPoints)
    {
        def.useHitPoints = useHitPoints;

        if (useHitPoints)
        {
            TryRestoreHpAllMaps(def);
        }
    }

    public static void TryRestoreHpOnMap(Map map)
    {
        foreach (ThingDef def in ControllerDefs())
        {
            RestoreHpOnMap(def, map);
        }

        RestoreHpOnMap(ULS_ThingDefOf.ULS_LiftConsole, map);
        ULS_ControllerContainerMapComponent.For(map)?.RefreshRepairs();
    }

    private static void TryRestoreHpAllMaps(ThingDef def)
    {
        if (Current.Game == null)
        {
            return;
        }

        foreach (Map map in Find.Maps)
        {
            RestoreHpOnMap(def, map);
        }
    }

    private static void RestoreHpOnMap(ThingDef def, Map map)
    {
        foreach (Thing thing in map.listerThings.ThingsOfDef(def))
        {
            if (thing.HitPoints <= 0)
            {
                thing.HitPoints = thing.MaxHitPoints;
            }
        }

        if (ULS_ControllerContainerMapComponent.For(map) is not { } component)
        {
            return;
        }

        foreach (Thing_ULS_ControllerContainer container in component.AllContainers)
        {
            foreach (ULS_LoweredRecord record in container.Records)
            {
                if (record.thing is { HitPoints: <= 0 } thing && thing.def == def)
                {
                    thing.HitPoints = thing.MaxHitPoints;
                }
            }
        }
    }
}
