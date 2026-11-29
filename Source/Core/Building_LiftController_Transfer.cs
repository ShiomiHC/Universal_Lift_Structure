namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    internal IntVec3 PreSwapPosition => preSwapPosition;

    internal ULS_ShipContainerCargo ShipCargo => shipContainerCargo;

    internal ULS_ShipContainerCargo GetOrCreateShipCargo() => shipContainerCargo ??= new ULS_ShipContainerCargo(this);

    internal void ClearShipCargo()
    {
        if (shipContainerCargo is { IsEmpty: false })
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_ShipContainerCargo_StaleContents", this,
                shipContainerCargo.Containers.Count);
        }

        shipContainerCargo = null;
    }

    internal void SetControllerGroupIdForGuard(int groupId)
    {
        ControllerGroupId = groupId;
        if (Spawned && Map != null)
        {
            ULS_AutoGroupPathing.DirtyPathingForController(Map, this);
        }
    }

    public void NotifyCarriedByShip()
    {
        Map?.GetComponent<ULS_AutoGroupMapComponent>()?.WriteTransferCrateFor(this);
    }

    public override void PreSwapMap()
    {
        base.PreSwapMap();

        NotifyCarriedByShip();

        ULS_GroupLiftRun run = AttachedLiftRun;
        if (run != null && cachedGroupComp != null)
        {
            Building structure = cachedGroupComp.StructureFor(this);
            ULS_LiftStructureRecord record = null;
            if (structure != null)
            {
                run.structureRecords.TryGetValue(structure, out record);
            }

            ULS_AutoGroupTransferCrate.Crate?.PutRun(thingIDNumber,
                run.CaptureProgress(Find.TickManager.TicksGame), structure, record);
            cachedGroupComp.DetachMemberFromRun(this);
        }

        preSwapPosition = Position;
    }

    public override void PostSwapMap()
    {
        base.PostSwapMap();

        int deltaRotInt = ULS_LoweredRecordShip.LandingDelta();

        if (HasLegacyLowered)
        {
            ConvertLegacyAfterShip(preSwapPosition.IsValid ? deltaRotInt : 0);
        }

        if (preSwapPosition.IsValid && deltaRotInt != 0)
        {
            RotateLoweredLinkMasks(deltaRotInt);
        }
    }

    private void RotateLoweredLinkMasks(int deltaRotInt)
    {
        if (loweredLinkMaskOffsets is not { Count: > 0 })
        {
            return;
        }

        Rot4 deltaRot = new Rot4(deltaRotInt);
        for (int i = 0; i < loweredLinkMaskOffsets.Count; i++)
        {
            loweredLinkMaskOffsets[i] = loweredLinkMaskOffsets[i].RotatedBy(deltaRot);
            if (loweredLinkMaskValues != null && i < loweredLinkMaskValues.Count)
            {
                int mask = loweredLinkMaskValues[i];
                loweredLinkMaskValues[i] = (byte)(ULS_LoweredRecordShip.RotateLinkNibble(mask & 0xF, deltaRotInt)
                                                 | (ULS_LoweredRecordShip.RotateLinkNibble(mask >> 4, deltaRotInt) << 4));
            }
        }
    }
}
