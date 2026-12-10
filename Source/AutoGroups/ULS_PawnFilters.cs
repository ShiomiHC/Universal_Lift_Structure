namespace Universal_Lift_Structure;

internal static class ULS_PawnFilters
{
    public const string PlayerFactionUid = "ULS_Preset_PlayerFaction";
    public const string NonHostileUid = "ULS_Preset_NonHostile";
    public const string ThreatUid = "ULS_Preset_Threat";
    public const string AnyUid = "ULS_Preset_Any";

    public static readonly ULS_PawnFilter[] Presets =
    {
        new(PlayerFactionUid, "ULS_PawnFilter_Preset_PlayerFaction", ULS_TargetColors.PlayerFaction,
            new ULS_PawnFilterRule(ULS_FactionBucket.PlayerFaction,
                ULS_PawnTypeBucket.All, ULS_ThreatCondition.NonHostile)),
        new(NonHostileUid, "ULS_PawnFilter_Preset_NonHostile", ULS_TargetColors.Friendly,
            new ULS_PawnFilterRule(ULS_FactionBucket.All & ~ULS_FactionBucket.ColonyPrisoner,
                ULS_PawnTypeBucket.All, ULS_ThreatCondition.NonHostile)),
        new(ThreatUid, "ULS_PawnFilter_Preset_ThreatPawn", ULS_TargetColors.Hostile,
            new ULS_PawnFilterRule(ULS_FactionBucket.All, ULS_PawnTypeBucket.All, ULS_ThreatCondition.ActiveThreat)),
        new(AnyUid, "ULS_PawnFilter_Preset_Unlimited", ULS_TargetColors.Any,
            new ULS_PawnFilterRule(ULS_FactionBucket.All, ULS_PawnTypeBucket.All, ULS_ThreatCondition.Any))
    };

    public static List<ULS_PawnFilter> Library => UniversalLiftStructureMod.Settings.pawnFilters;

    public static bool IsInLibrary(string uid) => FindInLibrary(uid) != null;

    private static ULS_PawnFilter FindInLibrary(string uid)
    {
        foreach (ULS_PawnFilter preset in Presets)
        {
            if (preset.uid == uid)
            {
                return preset;
            }
        }

        foreach (ULS_PawnFilter filter in Library)
        {
            if (filter.uid == uid)
            {
                return filter;
            }
        }

        return null;
    }

    public static ULS_PawnFilter Resolve(string uid)
    {
        if (uid.NullOrEmpty())
        {
            return null;
        }

        return FindInLibrary(uid) ?? ULS_PawnFilterGameComponent.Current?.TryGetCopy(uid);
    }

    public static string DefaultUidFor(ULS_PassageGroupKind kind)
    {
        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        return kind switch
        {
            ULS_PassageGroupKind.Door => settings.doorDefaultPawnFilter,
            ULS_PassageGroupKind.DetectRaise => settings.detectRaiseDefaultPawnFilter,
            ULS_PassageGroupKind.DetectLower => settings.detectLowerDefaultPawnFilter,
            _ => throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_PawnFilter_ManualNoDefault", kind))
        };
    }

    public static void SetDefault(ULS_PassageGroupKind kind, string uid)
    {
        if (!IsInLibrary(uid))
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_PawnFilter_DefaultNotInLibrary", uid));
        }

        switch (kind)
        {
            case ULS_PassageGroupKind.Door:
                ULS_SettingsEffects.Mutate(s => s.doorDefaultPawnFilter = uid);
                break;
            case ULS_PassageGroupKind.DetectRaise:
                ULS_SettingsEffects.Mutate(s => s.detectRaiseDefaultPawnFilter = uid);
                break;
            case ULS_PassageGroupKind.DetectLower:
                ULS_SettingsEffects.Mutate(s => s.detectLowerDefaultPawnFilter = uid);
                break;
            default:
                throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_PawnFilter_ManualNoDefault", kind));
        }
    }

    public static ULS_PawnFilter NewCustom()
    {
        ULS_PawnFilter filter = new()
        {
            uid = Guid.NewGuid().ToString("N"),
            label = NextNewName(),
            color = ULS_TargetColors.Any,
            rule = new ULS_PawnFilterRule(ULS_FactionBucket.All, ULS_PawnTypeBucket.All, ULS_ThreatCondition.Any)
        };
        Library.Add(filter);
        return filter;
    }

    private static string NextNewName()
    {
        HashSet<string> taken = new(Library.Select(f => f.label));
        if (ULS_PawnFilterGameComponent.Current != null)
        {
            taken.UnionWith(ULS_PawnFilterGameComponent.Current.Orphans.Select(f => f.label));
        }

        for (int n = 1;; n++)
        {
            string label = "ULS_PawnFilter_List_NewName".Translate(n);
            if (!taken.Contains(label))
            {
                return label;
            }
        }
    }

    public static ULS_PawnFilter Duplicate(ULS_PawnFilter source)
    {
        ULS_PawnFilter copy = NewCustom();
        string label = copy.label;
        copy.CopyFrom(source);
        copy.label = label;
        return copy;
    }

    public static ULS_PawnFilter EnsureEditable(ULS_PawnFilter filter)
    {
        if (filter.IsPreset)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_PawnFilter_PresetReadOnly", filter.uid));
        }

        if (!IsInLibrary(filter.uid))
        {
            ULS_PawnFilter imported = filter.CloneWithUid();
            Library.Add(imported);
            ULS_PawnFilterGameComponent.Current?.RemoveCopy(filter.uid);
            return imported;
        }

        return filter;
    }

    public static AcceptanceReport CanDelete(ULS_PawnFilter filter)
    {
        if (filter.IsPreset)
        {
            return "ULS_PawnFilter_Preset_ReadOnly".Translate();
        }

        if (filter.uid == DefaultUidFor(ULS_PassageGroupKind.Door) ||
            filter.uid == DefaultUidFor(ULS_PassageGroupKind.DetectRaise) ||
            filter.uid == DefaultUidFor(ULS_PassageGroupKind.DetectLower))
        {
            return "ULS_Message_PawnFilter_IsDefault".Translate();
        }

        return true;
    }

    public static AcceptanceReport TryDelete(ULS_PawnFilter filter)
    {
        AcceptanceReport allowed = CanDelete(filter);
        if (!allowed.Accepted)
        {
            return allowed;
        }

        if (Current.Game != null)
        {
            foreach (Map map in Find.Maps)
            {
                map.GetComponent<ULS_AutoGroupMapComponent>()?.Config.ForgetPawnFilter(filter.uid);
            }

            ULS_AutoGroupTransferCrate.Crate?.ForgetPawnFilter(filter.uid);
        }

        Library.Remove(filter);
        ULS_PawnFilterGameComponent.Current?.RemoveCopy(filter.uid);
        return true;
    }

    public static void ResetLibrary()
    {
        ULS_SettingsEffects.Mutate(s =>
        {
            s.doorDefaultPawnFilter = NonHostileUid;
            s.detectRaiseDefaultPawnFilter = ThreatUid;
            s.detectLowerDefaultPawnFilter = PlayerFactionUid;
        });
        for (int i = Library.Count - 1; i >= 0; i--)
        {
            if (CountUsersInGame(Library[i].uid) > 0 || IsReferencedInTransit(Library[i].uid))
            {
                ULS_PawnFilterGameComponent.Current.PutCopy(Library[i].CloneWithUid());
            }

            Library.RemoveAt(i);
        }
    }

    internal static bool IsReferencedInTransit(string uid)
    {
        ULS_AutoGroupTransferCrate crate = ULS_AutoGroupTransferCrate.Crate;
        if (crate == null)
        {
            return false;
        }

        HashSet<string> uids = new();
        crate.CollectPawnFilterUids(uids);
        return uids.Contains(uid);
    }

    internal static int CountUsersInGame(string uid)
    {
        if (Current.Game == null)
        {
            return 0;
        }

        int count = 0;
        foreach (Map map in Find.Maps)
        {
            count += map.GetComponent<ULS_AutoGroupMapComponent>()?.Config.CountGroupsUsingPawnFilter(uid) ?? 0;
        }

        return count;
    }

    public static void NotifyChanged()
    {
        if (Current.Game == null)
        {
            return;
        }

        foreach (Map map in Find.Maps)
        {
            map.GetComponent<ULS_AutoGroupMapComponent>()?.Config.NotifyPawnFiltersChanged();
        }
    }
}
