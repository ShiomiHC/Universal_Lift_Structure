namespace Universal_Lift_Structure;

internal static class ULS_OverlayLayers
{
    internal static bool IsPlacingOrZoning()
    {
        return Find.DesignatorManager.SelectedDesignator is Designator_Place or Designator_Zone;
    }

    internal static bool IsLinkedRangeHover()
    {
        return IsPlacingOrZoning() ||
               Find.DesignatorManager.SelectedDesignator is Designator_Deconstruct or Designator_Uninstall;
    }

    internal static ThingDef PlacingThingDef()
    {
        return Find.DesignatorManager.SelectedDesignator is Designator_Place place && place.CanRemainSelected()
            ? place.PlacingDef as ThingDef
            : null;
    }

    internal static ULS_OverlayWhen ActiveAllGroups()
    {
        ULS_OverlayWhen when = ULS_OverlayWhen.None;
        if (UniversalLiftStructureMod.Settings.showLiftOverview)
        {
            when |= ULS_OverlayWhen.Overview;
        }

        if (IsPlacingOrZoning())
        {
            when |= ULS_OverlayWhen.Placing;
        }

        return when;
    }

    internal static bool Shows(ULS_OverlayWhen item, ULS_OverlayWhen allGroups, bool selected)
    {
        return (item & allGroups) != 0 || selected && (item & ULS_OverlayWhen.Selected) != 0;
    }

    internal static bool AllGroupGhosts(ULS_OverlayWhen allGroups)
    {
        return (UniversalLiftStructureMod.Settings.overlayGhosts & allGroups) != 0;
    }

    internal static ULS_GroupLabelStyle LabelStyle(ULS_OverlayWhen allGroups, bool selected)
    {
        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        ULS_GroupLabelStyle style = ULS_GroupLabelStyle.None;
        if ((allGroups & ULS_OverlayWhen.Overview) != 0 && settings.overlayLabelOverview > style)
        {
            style = settings.overlayLabelOverview;
        }

        if ((allGroups & ULS_OverlayWhen.Placing) != 0 && settings.overlayLabelPlacing > style)
        {
            style = settings.overlayLabelPlacing;
        }

        if (selected && settings.overlayLabelSelected > style)
        {
            style = settings.overlayLabelSelected;
        }

        return style;
    }

    internal static Color GroupColor(ULS_AutoGroupMapComponent autoComp, int groupId, float alpha)
    {
        Color color = ULS_Palette.GroupOutline;
        if (autoComp.TryGetGroupFilterView(groupId, out ULS_GroupFilterView view))
        {
            color = view.color;
        }

        color.a = alpha;
        return color;
    }

    internal static bool NeedsOverviewCellMark(Map map, IntVec3 cell, bool allGhosts)
    {
        if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
        {
            return true;
        }

        if (allGhosts && controller.CoveringLoweredEdifice != null)
        {
            return false;
        }

        if (cell.GetEdifice(map) != null)
        {
            return true;
        }

        return !ULS_ControllerPaint.Of(controller).Drawn;
    }

    internal static void CollectSelectedGroupIds(Map map, List<int> outGroupIds)
    {
        outGroupIds.Clear();
        List<object> selected = Find.Selector.SelectedObjects;
        for (int i = 0; i < selected.Count; i++)
        {
            Building_LiftController controller;
            if (selected[i] is Building_LiftController direct)
            {
                controller = direct;
            }
            else if (selected[i] is Building building && ULS_Utility.TryGetAnyControllerUnderThing(building,
                         out Building_LiftController under, out _))
            {
                controller = under;
            }
            else
            {
                continue;
            }

            if (controller is not { Spawned: true } || controller.Map != map || controller.ControllerGroupId < 1 ||
                outGroupIds.Contains(controller.ControllerGroupId))
            {
                continue;
            }

            outGroupIds.Add(controller.ControllerGroupId);
        }
    }
}
