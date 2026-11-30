namespace Universal_Lift_Structure;

public static class ULS_LegacyNames
{
    private const string Ns = "Universal_Lift_Structure.";

    private static readonly Dictionary<string, Type> TypeByLegacyName = new()
    {
        [Ns + "Building_WallController"] = typeof(Building_LiftController),
        [Ns + "JobDriver_FlickLiftStructure"] = typeof(JobDriver_ULS_OperateLiftController),
        [Ns + "WorkGiver_FlickLiftStructure"] = typeof(WorkGiver_ULS_OperateLiftController),
        [Ns + "CompProperties_LiftConsole"] = typeof(CompProperties_ULS_LiftConsole),
        [Ns + "ULS_PlaceRule_WallController"] = typeof(PlaceWorker_ULS_LiftController),
        [Ns + "ULS_StatPart_StoredMarketValue"] = typeof(StatPart_ULS_LoweredMarketValue),
        [Ns + "ULS_LiftRequestMapComponent"] = typeof(ULS_LegacyLiftRequestMapComponent),
        [Ns + "ULS_LiftRequest"] = typeof(ULS_LegacyLiftRequest),
        [Ns + "ULS_MultiCellGroupMapComponent"] = typeof(ULS_LegacyMultiCellGroupMapComponent),
        [Ns + "ULS_MultiCellGroupRecord"] = typeof(ULS_LegacyMultiCellGroupRecord),
    };

    private static readonly Dictionary<string, string> ThingDefByLegacyName = BuildPrefixed(new[]
    {
        ("ULS_WallController", "ULS_LiftController"),
        ("ULS_WallController_Auto", "ULS_LiftController_Auto"),
        ("ULS_WallController_Bridge", "ULS_LiftController_Water"),
        ("ULS_WallController_BridgeAuto", "ULS_LiftController_WaterAuto"),
    });

    private static readonly Dictionary<Type, Dictionary<string, string>> DefByLegacyName = new()
    {
        [typeof(ThingDef)] = ThingDefByLegacyName,
        [typeof(JobDef)] = new() { ["ULS_FlickLiftStructure"] = "ULS_OperateLiftController" },
        [typeof(WorkGiverDef)] = new() { ["ULS_FlickLiftStructure"] = "ULS_OperateLiftController" },
        [typeof(TerrainDef)] = new() { ["ULS_LiftBridge"] = "ULS_LiftBase", ["ULS_ControllerDeck"] = "ULS_LiftBase" },
    };

    private static readonly Dictionary<ushort, string> TerrainByLegacyShortHash = new()
    {
        [ComputeShortHash("ULS_LiftBridge")] = "ULS_LiftBase",
        [ComputeShortHash("ULS_ControllerDeck")] = "ULS_LiftBase",
    };


    internal static Type TypeFor(string legacyFullName)
    {
        return legacyFullName != null && TypeByLegacyName.TryGetValue(legacyFullName, out Type type) ? type : null;
    }

    internal static string DefNameFor(Type defType, string legacyDefName)
    {
        return legacyDefName != null && DefByLegacyName.TryGetValue(defType, out Dictionary<string, string> map) &&
               map.TryGetValue(legacyDefName, out string current)
            ? current
            : null;
    }

    internal static TerrainDef TerrainFor(ushort legacyShortHash)
    {
        return TerrainByLegacyShortHash.TryGetValue(legacyShortHash, out string defName)
            ? DefDatabase<TerrainDef>.GetNamed(defName)
            : null;
    }

    private static Dictionary<string, string> BuildPrefixed((string legacy, string current)[] pairs)
    {
        string[] prefixes =
        {
            "",
            ThingDefGenerator_Buildings.BlueprintDefNamePrefix,
            ThingDefGenerator_Buildings.InstallBlueprintDefNamePrefix,
            ThingDefGenerator_Buildings.BuildingFrameDefNamePrefix,
        };

        Dictionary<string, string> map = new();
        foreach ((string legacy, string current) in pairs)
        {
            foreach (string prefix in prefixes)
            {
                map.Add(prefix + legacy, prefix + current);
            }
        }

        return map;
    }

    private static ushort ComputeShortHash(string defName)
    {
        ushort hash = (ushort)(GenText.StableStringHash(defName) % 65535);
        return hash == 0 ? (ushort)1 : hash;
    }
}
