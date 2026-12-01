namespace Universal_Lift_Structure;

internal static class ULS_RuinDefs
{
    private const string RuinPrefix = "ULS_ShaftRuin_";

    internal static bool EffectiveRotatable(ThingDef loweredDef)
    {
        return loweredDef.rotatable || loweredDef.size.x != loweredDef.size.z;
    }

    internal static bool IsRuinDef(ThingDef def)
    {
        return def != null && def.thingClass == typeof(Building_ULS_ControllerRuin);
    }

    internal static bool IsGeneratedRuinDef(ThingDef def)
    {
        return IsRuinDef(def) && def.defName.StartsWith(RuinPrefix);
    }

    internal static string RuinNameFor(IntVec2 size, bool rotatable)
    {
        return RuinPrefix + size.x + "x" + size.z + (rotatable ? "_Rot" : "_Fixed");
    }

    internal static ThingDef FixedRuinDef => ULS_ThingDefOf.ULS_ShaftRuin;

    internal static ThingDef GetOrCreateRuin(IntVec2 size, bool rotatable)
    {
        if (size == IntVec2.One)
        {
            return FixedRuinDef;
        }

        if (size.x < 1 || size.z < 1)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_RuinDefs_RuinSizeInvalid", size));
        }

        string defName = RuinNameFor(size, rotatable);
        ThingDef existing = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
        if (existing != null)
        {
            if (IsRuinDef(existing))
            {
                ULS_RuinDefRegistry.NoteGenerated(existing);
                return existing;
            }

            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_RuinDefs_RuinNameTaken", defName));
        }

        return Register(BuildRuin(size, rotatable, defName));
    }

    internal static ThingDef TryRestore(IntVec2 size, bool rotatable)
    {
        ULS_LogText.Part reason = null;
        if (size.x < 1 || size.z < 1)
        {
            reason = ULS_LogText.Fragment("ULS_Log_Frag_RuinDefs_SizeInvalid");
        }
        else
        {
            string defName = size == IntVec2.One ? null : RuinNameFor(size, rotatable);
            ThingDef existing = defName == null ? null : DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (existing != null && !IsRuinDef(existing))
            {
                reason = ULS_LogText.Fragment("ULS_Log_Frag_RuinDefs_NameTaken", defName);
            }
        }

        if (reason != null)
        {
            ULS_LogText.Report("ULS_Log_Error_Save_RuinDefs_RecordSkipped", size, reason);
            return null;
        }

        return GetOrCreateRuin(size, rotatable);
    }

    private static ThingDef Register(ThingDef def)
    {
        def.ResolveDefNameHash();
        def.PostLoad();
        def.shortHash = NextFreeShortHash(def.defName);
        DefDatabase<ThingDef>.Add(def);
        DefDatabase<ThingDef>.InitializeShortHashDictionary();
        def.ResolveReferences();

        ULS_RuinDefRegistry.NoteGenerated(def);
        return def;
    }

    private static ThingDef BuildRuin(IntVec2 size, bool rotatable, string defName)
    {
        ThingDef fixedDef = FixedRuinDef;
        return new ThingDef
        {
            defName = defName,
            label = fixedDef.label,
            description = fixedDef.description,
            category = ThingCategory.Building,
            thingClass = typeof(Building_ULS_ControllerRuin),
            size = size,
            rotatable = rotatable,
            selectable = true,
            useHitPoints = false,
            destroyable = true,
            passability = Traversability.Standable,
            pathCost = 0,
            fillPercent = 0f,
            blockLight = false,
            blockPlants = fixedDef.blockPlants,
            drawerType = DrawerType.MapMeshOnly,
            altitudeLayer = fixedDef.altitudeLayer,
            terrainAffordanceNeeded = fixedDef.terrainAffordanceNeeded,
            tickerType = fixedDef.tickerType,
            isSaveable = true,
            leaveResourcesWhenKilled = false,
            graphicData = new GraphicData
            {
                texPath = fixedDef.graphicData.texPath,
                graphicClass = fixedDef.graphicData.graphicClass,
                drawSize = new Vector2(size.x, size.z)
            },
            statBases = new List<StatModifier>
            {
                new StatModifier
                {
                    stat = StatDefOf.WorkToBuild,
                    value = fixedDef.statBases.First(modifier => modifier.stat == StatDefOf.WorkToBuild).value
                }
            },
            building = new BuildingProperties { isEdifice = false, isInert = true },
            inspectorTabs = new List<Type>(fixedDef.inspectorTabs),
            generated = true,
        };
    }

    private static ushort NextFreeShortHash(string defName)
    {
        HashSet<ushort> taken = new HashSet<ushort>();
        foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            taken.Add(def.shortHash);
        }

        ushort hash = (ushort)(GenText.StableStringHash(defName) % 65535);
        while (hash == 0 || taken.Contains(hash))
        {
            hash++;
        }

        return hash;
    }
}
