namespace Universal_Lift_Structure;

internal sealed class ULS_DoorLowerVerdicts
{
    private readonly ULS_AutoGroupMapComponent autoComp;

    internal ULS_DoorLowerVerdicts(ULS_AutoGroupMapComponent autoComp)
    {
        this.autoComp = autoComp;
    }

    private readonly HashSet<int> doorVerdictDirtyGroupIds = new();

    internal void MarkDoorVerdictDirty(int groupId)
    {
        if (groupId >= 1)
        {
            doorVerdictDirtyGroupIds.Add(groupId);
        }
    }

    internal void NotifyDoorLowerRejected(int groupId)
    {
        if (autoComp.recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record) &&
            record.kind == ULS_PassageGroupKind.Door)
        {
            SetLowerAccepted(groupId, record, false);
        }
    }

    internal void RefreshDoorLowerVerdicts()
    {
        if (doorVerdictDirtyGroupIds.Count == 0)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = autoComp.GroupComp;
        if (groupComp == null)
        {
            return;
        }

        using var _ = new PooledList<int>(out var groupIds);
        groupIds.AddRange(doorVerdictDirtyGroupIds);
        doorVerdictDirtyGroupIds.Clear();
        foreach (int groupId in groupIds)
        {
            if (!autoComp.recordByGroupId.TryGetValue(groupId, out ULS_AutoGroupRecord record))
            {
                continue;
            }

            if (record.kind != ULS_PassageGroupKind.Door)
            {
                SetLowerAccepted(groupId, record, true);
                continue;
            }

            if (!AllMembersRestingRaised(groupComp, groupId))
            {
                continue;
            }

            SetLowerAccepted(groupId, record, groupComp.GetGroupLowerVerdict(groupId).ok);
        }
    }

    private void SetLowerAccepted(int groupId, ULS_AutoGroupRecord record, bool accepted)
    {
        if (record.lowerAccepted == accepted)
        {
            return;
        }

        record.lowerAccepted = accepted;
        autoComp.PassageFacts.PublishPassageFacts(groupId, notifyPassageChanged: true);
    }

    private bool AllMembersRestingRaised(ULS_ControllerGroupMapComponent groupComp, int groupId)
    {
        if (!groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return false;
        }

        foreach (IntVec3 cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(autoComp.map, cell, out Building_LiftController member) &&
                member.LiftPhase != ULS_LiftPhase.Raised)
            {
                return false;
            }
        }

        return true;
    }
}
