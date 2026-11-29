namespace Universal_Lift_Structure;

public partial class ULS_AutoGroupMapComponent
{
    internal const string LegacyFriendlyUid = "ULS_Legacy_Friendly";
    internal const string LegacyNeutralUid = "ULS_Legacy_Neutral";
    internal const string LegacyHostileUid = "ULS_Legacy_Hostile";

    private void LoadLegacyKeys()
    {
        List<int> targetKeys = null;
        List<ULS_DetectionTarget> targetValues = null;
        Dictionary<int, ULS_DetectionTarget> legacyTargets = null;
        Scribe_Collections.Look(ref legacyTargets, "filterTypeByGroupId", LookMode.Value, LookMode.Value,
            ref targetKeys, ref targetValues);
        DropUndefinedTargets(legacyTargets);

        if (groupModeByGroupId == null || groupModeByGroupId.Count == 0)
        {
            List<int> invertedKeys = null;
            List<bool> invertedValues = null;
            Dictionary<int, bool> legacyInverted = null;
            Scribe_Collections.Look(ref legacyInverted, "invertedModeByGroupId", LookMode.Value, LookMode.Value,
                ref invertedKeys, ref invertedValues);
            Dictionary<int, ULS_PassageGroupKind> modes = LegacyModes(legacyInverted, legacyTargets);
            if (modes.Count > 0)
            {
                groupModeByGroupId = modes;
            }
        }

        if ((pawnFilterUidByGroupId == null || pawnFilterUidByGroupId.Count == 0) && legacyTargets is { Count: > 0 })
        {
            pawnFilterUidByGroupId = new Dictionary<int, string>(legacyTargets.Count);
            foreach (KeyValuePair<int, ULS_DetectionTarget> entry in legacyTargets)
            {
                pawnFilterUidByGroupId[entry.Key] = EnsureLegacyCopy(entry.Value);
            }
        }
    }

    private static void DropUndefinedTargets(Dictionary<int, ULS_DetectionTarget> targets)
    {
        if (targets == null)
        {
            return;
        }

        List<int> undefined = null;
        foreach (KeyValuePair<int, ULS_DetectionTarget> entry in targets)
        {
            if (!Enum.IsDefined(entry.Value))
            {
                (undefined ??= new List<int>()).Add(entry.Key);
            }
        }

        if (undefined == null)
        {
            return;
        }

        foreach (int groupId in undefined)
        {
            ULS_LogText.Report("ULS_Log_Error_Save_AutoGroup_LegacyTargetDropped", groupId, (int)targets[groupId]);
            targets.Remove(groupId);
        }
    }

    private static Dictionary<int, ULS_PassageGroupKind> LegacyModes(Dictionary<int, bool> inverted,
        Dictionary<int, ULS_DetectionTarget> targets)
    {
        Dictionary<int, ULS_PassageGroupKind> modes = new();
        HashSet<int> groupIds = new();
        if (inverted != null)
        {
            groupIds.UnionWith(inverted.Keys);
        }

        if (targets != null)
        {
            groupIds.UnionWith(targets.Keys);
        }

        foreach (int groupId in groupIds)
        {
            bool isInverted = inverted != null && inverted.TryGetValue(groupId, out bool value) && value;

            ULS_DetectionTarget target = targets != null && targets.TryGetValue(groupId, out ULS_DetectionTarget t)
                ? t
                : ULS_DetectionTarget.Friendly;
            modes[groupId] = isInverted
                ? ULS_PassageGroupKind.DetectRaise
                : target switch
                {
                    ULS_DetectionTarget.Friendly => ULS_PassageGroupKind.Door,
                    ULS_DetectionTarget.Hostile or ULS_DetectionTarget.Neutral => ULS_PassageGroupKind.DetectLower,
                    _ => throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Save_AutoGroup_LegacyTargetUndefined", target))
                };
        }

        return modes;
    }

    private static string EnsureLegacyCopy(ULS_DetectionTarget target)
    {
        ULS_PawnFilterGameComponent copies = ULS_PawnFilterGameComponent.Current ??
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Save_AutoGroup_LegacyFilterCopyMissing"));
        string uid = target switch
        {
            ULS_DetectionTarget.Friendly => LegacyFriendlyUid,
            ULS_DetectionTarget.Neutral => LegacyNeutralUid,
            ULS_DetectionTarget.Hostile => LegacyHostileUid,
            _ => throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Save_AutoGroup_LegacyTargetUndefined", target))
        };
        if (copies.TryGetCopy(uid) == null)
        {
            copies.PutCopy(NewLegacyCopy(target, uid));
        }

        return uid;
    }

    private static ULS_PawnFilter NewLegacyCopy(ULS_DetectionTarget target, string uid)
    {
        (ULS_FactionBucket factions, ULS_ThreatCondition threat, string labelKey, Color color) = target switch
        {
            ULS_DetectionTarget.Hostile => (ULS_FactionBucket.All, ULS_ThreatCondition.Hostile,
                "ULS_Legacy_PawnFilter_Name_Hostile", ULS_TargetColors.Hostile),
            ULS_DetectionTarget.Friendly => (ULS_FactionBucket.PlayerFaction | ULS_FactionBucket.Slave |
                ULS_FactionBucket.OtherFaction | ULS_FactionBucket.ColonyPrisoner, ULS_ThreatCondition.NonHostile,
                "ULS_Legacy_PawnFilter_Name_Friendly", ULS_TargetColors.Friendly),
            ULS_DetectionTarget.Neutral => (ULS_FactionBucket.NoFaction, ULS_ThreatCondition.NonHostile,
                "ULS_Legacy_PawnFilter_Name_Neutral", ULS_TargetColors.Neutral),
            _ => throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Save_AutoGroup_LegacyTargetUndefined", target))
        };
        return new ULS_PawnFilter
        {
            uid = uid,
            label = labelKey.Translate(),
            color = color,
            rule = new ULS_PawnFilterRule(factions, ULS_PawnTypeBucket.All, threat)
        };
    }

    internal void MoveGroupConfig(int fromGroupId, int toGroupId)
    {
        ULS_ControllerGroupMapComponent.MoveKey(pawnFilterUidByGroupId, fromGroupId, toGroupId);
        ULS_ControllerGroupMapComponent.MoveKey(groupModeByGroupId, fromGroupId, toGroupId);
    }

    internal void ClearGroupConfig(int groupId)
    {
        pawnFilterUidByGroupId?.Remove(groupId);
        groupModeByGroupId?.Remove(groupId);
    }

    internal void CopyGroupConfig(int fromGroupId, int toGroupId)
    {
        ClearGroupConfig(toGroupId);
        if (pawnFilterUidByGroupId != null && pawnFilterUidByGroupId.TryGetValue(fromGroupId, out string pawnFilterUid))
        {
            pawnFilterUidByGroupId[toGroupId] = pawnFilterUid;
        }

        if (groupModeByGroupId != null && groupModeByGroupId.TryGetValue(fromGroupId, out ULS_PassageGroupKind mode))
        {
            groupModeByGroupId[toGroupId] = mode;
        }
    }
}
