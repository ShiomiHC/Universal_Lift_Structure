namespace Universal_Lift_Structure;

internal static class ULS_GroupMembershipRules
{
    internal const string TraySwitchingKey = "ULS_Message_GroupAssign_TraySwitching";
    private const string MixKey = "ULS_Message_GroupAssign_MixAutoAndManual";
    internal const string BusyKey = "ULS_Message_GroupAssign_Lifting";
    private const string RestMismatchKey = "ULS_Message_GroupAssign_LiftStateMismatch";
    private const string DeckMismatchKey = "ULS_Message_GroupAssign_WaterMismatch";

    public static bool CanJoin(Map map, IReadOnlyList<Building_LiftController> joiners, int targetGroupId,
        out string rejectKey)
    {
        rejectKey = null;
        bool anyAuto = false;
        bool anyManual = false;
        bool anyWater = false;
        bool anyLand = false;
        foreach (Building_LiftController joiner in joiners)
        {
            if (!IsJoiner(map, joiner, targetGroupId))
            {
                continue;
            }

            if (ULS_AutoGroupUtility.IsAutoController(joiner))
            {
                anyAuto = true;
            }
            else
            {
                anyManual = true;
            }

            if (Comp_ULS_ControllerDeck.IsWaterVariant(joiner))
            {
                anyWater = true;
            }
            else
            {
                anyLand = true;
            }
        }

        if (!anyAuto && !anyManual)
        {
            return true;
        }

        if (anyAuto && anyManual)
        {
            rejectKey = MixKey;
            return false;
        }

        if (anyWater && anyLand)
        {
            rejectKey = DeckMismatchKey;
            return false;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        foreach (Building_LiftController joiner in joiners)
        {
            if (IsJoiner(map, joiner, targetGroupId) && groupComp.LiftRuns.HasActiveLiftInGroup(joiner.ControllerGroupId))
            {
                rejectKey = BusyKey;
                return false;
            }
        }

        if (groupComp.LiftRuns.HasActiveLiftInGroup(targetGroupId))
        {
            rejectKey = BusyKey;
            return false;
        }

        bool targetSwitching = groupComp.Intents.IsTraySwitching(targetGroupId) &&
                             groupComp.TryGetGroupControllerCells(targetGroupId, out var targetCells) && targetCells.Count > 0;
        if (targetSwitching || joiners.Any(joiner =>
            IsJoiner(map, joiner, targetGroupId) && groupComp.Intents.IsTraySwitching(joiner.ControllerGroupId)))
        {
            rejectKey = TraySwitchingKey;
            return false;
        }

        if (!CompositionAccepts(map, targetGroupId, anyAuto))
        {
            rejectKey = MixKey;
            return false;
        }

        if (!VariantAccepts(groupComp, targetGroupId, anyWater))
        {
            rejectKey = DeckMismatchKey;
            return false;
        }

        bool targetHasRest = groupComp.GetGroupRestState(targetGroupId, out ULS_RestPosition expected) ==
                             ULS_GroupRestState.Uniform;
        foreach (Building_LiftController joiner in joiners)
        {
            if (!IsJoiner(map, joiner, targetGroupId))
            {
                continue;
            }

            if (!targetHasRest)
            {
                expected = joiner.RestPosition;
                targetHasRest = true;
            }
            else if (joiner.RestPosition != expected)
            {
                rejectKey = RestMismatchKey;
                return false;
            }
        }

        return true;
    }

    public static bool CanJoinOnSpawn(Map map, bool auto, bool water, ULS_RestPosition? carriedRest, int targetGroupId,
        int replacedGroupId = 0)
    {
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp.LiftRuns.HasActiveLiftInGroup(targetGroupId) ||
            (targetGroupId != replacedGroupId && groupComp.Intents.IsTraySwitching(targetGroupId)) ||
            !CompositionAccepts(map, targetGroupId, auto) ||
            !VariantAccepts(groupComp, targetGroupId, water))
        {
            return false;
        }

        return groupComp.GetGroupRestState(targetGroupId, out ULS_RestPosition groupRest) != ULS_GroupRestState.Uniform ||
               !carriedRest.HasValue || carriedRest.Value == groupRest;
    }

    private static bool IsJoiner(Map map, Building_LiftController controller, int targetGroupId)
    {
        return controller != null && controller.Map == map && controller.ControllerGroupId != targetGroupId;
    }

    private static bool VariantAccepts(ULS_ControllerGroupMapComponent groupComp, int targetGroupId, bool water)
    {
        return !groupComp.TryGetGroupWaterVariant(targetGroupId, out bool groupWater) || groupWater == water;
    }

    private static bool CompositionAccepts(Map map, int targetGroupId, bool auto)
    {
        return map.GetComponent<ULS_AutoGroupMapComponent>().GetGroupComposition(targetGroupId) switch
        {
            ULS_GroupComposition.Empty => true,
            ULS_GroupComposition.Auto => auto,
            ULS_GroupComposition.Manual => !auto
        };
    }
}
