namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    private bool TakeOverInPlace(Map map, out bool oldWasSelected, out int replacedGroupId)
    {
        oldWasSelected = false;
        replacedGroupId = 0;
        if (map == null || controllerGroupId >= 1 || HasLegacyLowered)
        {
            return false;
        }

        Building_LiftController old = null;
        List<Thing> things = map.thingGrid.ThingsListAtFast(Position);
        for (int i = 0; i < things.Count; i++)
        {
            if (things[i] is Building_LiftController found && found != this && !found.Destroyed)
            {
                old = found;
                break;
            }
        }

        if (old == null)
        {
            return false;
        }

        string reasonKey = null;
        if (!ULS_ControllerReplace.CanTakeOver(def, old.def) || ULS_ControllerReplace.StateBlocks(old, out reasonKey))
        {
            if (reasonKey == null || !DebugSettings.godMode)
            {
                ULS_LogText.Report("ULS_Log_Error_Loss_LiftController_ReplaceFallback", map, def.defName, Position,
                    old, reasonKey ?? nameof(ULS_ControllerReplace.CanTakeOver));
            }

            old.Destroy(DestroyMode.Vanish);
            return false;
        }

        oldWasSelected = Find.Selector.IsSelected(old);
        replacedGroupId = old.ControllerGroupId;
        old.ThresholdSwitchInPlaceTo(this);

        ULS_ControllerReplace.Replacing = old;
        try
        {
            old.Destroy(DestroyMode.Deconstruct);
        }
        finally
        {
            ULS_ControllerReplace.Replacing = null;
        }

        return true;
    }

    private void ThresholdSwitchInPlaceTo(Building_LiftController target)
    {
        target.restPosition = restPosition;
        target.restPlatformDepth = restPlatformDepth;
        target.carriedSnow = carriedSnow;
        target.carriedSand = carriedSand;
        target.coverClosedTick = coverClosedTick;
        target.plateSnow = plateSnow;
        target.plateSand = plateSand;
        target.coverOpenedTick = coverOpenedTick;
        TransferLoweredLinkMaskTo(target);
        TransferTraysTo(target);
        TransferTrayExpansionTo(target);
    }

    internal void TransferLoweredLinkMaskTo(Building_LiftController target)
    {
        target.loweredLinkMaskOffsets = loweredLinkMaskOffsets;
        target.loweredLinkMaskValues = loweredLinkMaskValues;

        loweredLinkMaskOffsets = new List<IntVec3>();
        loweredLinkMaskValues = new List<byte>();
    }

    private void ResetLoweredPresentation()
    {
        ULS_PlatformCover.Open(this);
        restPlatformDepth = -1f;
    }
}
