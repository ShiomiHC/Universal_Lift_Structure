namespace Universal_Lift_Structure;

internal sealed class ULS_PassageFactTable
{
    private readonly ULS_AutoGroupMapComponent autoComp;

    internal ULS_PassageFactTable(ULS_AutoGroupMapComponent autoComp)
    {
        this.autoComp = autoComp;
    }

    private sealed class GroupPassageFacts
    {
        public readonly ULS_PassageGroupKind kind;
        public readonly bool disabled;
        public readonly bool allMembersPowered;
        public readonly bool lowerAccepted;
        public readonly ULS_PawnFilterRule rule;

        public GroupPassageFacts(ULS_PassageGroupKind kind, bool disabled, bool allMembersPowered,
            bool lowerAccepted, ULS_PawnFilterRule rule)
        {
            this.kind = kind;
            this.disabled = disabled;
            this.allMembersPowered = allMembersPowered;
            this.lowerAccepted = lowerAccepted;
            this.rule = rule;
        }
    }

    private GroupPassageFacts[] passageFactsByGroupId = new GroupPassageFacts[1001];

    public ULS_GroupPassageState GetGroupPassageState(int groupId)
    {
        GroupPassageFacts facts = PassageFactsOf(groupId);
        if (facts == null)
        {
            return ULS_GroupPassageState.Manual;
        }

        bool door = facts.kind == ULS_PassageGroupKind.Door;
        bool doorDriveReady = door &&
                            !facts.disabled &&
                            facts.allMembersPowered;
        return new ULS_GroupPassageState(facts.kind, doorDriveReady, door && facts.lowerAccepted);
    }

    public bool TryGetPassageRule(int groupId, out ULS_PawnFilterRule rule)
    {
        GroupPassageFacts facts = PassageFactsOf(groupId);
        rule = facts?.rule ?? default;
        return facts != null;
    }

    private GroupPassageFacts PassageFactsOf(int groupId)
    {
        GroupPassageFacts[] table = passageFactsByGroupId;
        return groupId >= 1 && groupId < table.Length ? table[groupId] : null;
    }

    internal void PublishPassageFacts(int groupId, bool notifyPassageChanged)
    {
        WritePassageFacts(groupId);
        if (notifyPassageChanged)
        {
            ULS_AutoGroupPathing.NotifyPassageChanged(autoComp.map, groupId);
        }
    }

    private void WritePassageFacts(int groupId)
    {
        if (groupId < 1)
        {
            return;
        }

        GroupPassageFacts next = null;
        if (autoComp.recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
        {
            GroupPassageFacts current = PassageFactsOf(groupId);
            if (current != null &&
                current.kind == record.kind &&
                current.disabled == record.disabled &&
                current.allMembersPowered == record.allMembersPowered &&
                current.lowerAccepted == record.lowerAccepted &&
                current.rule.Equals(record.filterRule))
            {
                return;
            }

            next = new GroupPassageFacts(record.kind, record.disabled, record.allMembersPowered, record.lowerAccepted,
                record.filterRule);
        }

        if (groupId >= passageFactsByGroupId.Length)
        {
            if (next == null)
            {
                return;
            }

            if (groupId > ULS_ControllerGroupMapComponent.MaxGroupId)
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_AutoGroup_GroupIdAboveMax", autoComp.map,
                    groupId, ULS_ControllerGroupMapComponent.MaxGroupId);
                return;
            }

            int grownLength = Math.Min(Math.Max(groupId + 1, passageFactsByGroupId.Length * 2),
                ULS_ControllerGroupMapComponent.MaxGroupId + 1);
            GroupPassageFacts[] grown = new GroupPassageFacts[grownLength];
            Array.Copy(passageFactsByGroupId, grown, passageFactsByGroupId.Length);
            passageFactsByGroupId = grown;
        }

        passageFactsByGroupId[groupId] = next;
        ULS_ControllerGroupMapComponent groups = autoComp.GroupComp;
        if (groups != null && groups.controllerCellsByGroupId.TryGetValue(groupId, out var cells))
        {
            foreach (IntVec3 cell in cells)
            {
                groups.PassageControllerAt(cell)?.InvalidatePassage();
            }
        }
    }
}
