using System.Text;

namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    internal ULS_PowerSupplyState powerSupplyState = ULS_PowerSupplyState.NoSupply;
    internal ULS_PowerBlock powerBlock;
    private OverlayHandle? needsPowerOverlayHandle;

    internal bool powerOverlaySyncPending = true;

    internal float CurrentPowerDemand()
    {
        ULS_ControllerPowerExtension powerProps = def.GetModExtension<ULS_ControllerPowerExtension>();
        float demand = powerProps.idlePower;
        ULS_GroupLiftRun run = AttachedLiftRun;
        float perController;
        if (run == null)
        {
            perController = demand;
        }
        else
        {
            float activePower = powerProps.liftPowerBase *
                MathF.Pow(run.speedFactor, powerProps.boostPowerExponent);

            perController = demand + activePower;
        }

        return perController;
    }

    internal float PowerBlockSpeedFactor => powerBlock?.speedFactor ?? 1f;

    internal void NotifyPowerDemandChanged()
    {
        Map?.GetComponent<ULS_PowerSupplyMapComponent>().MarkLoadDirty();
    }

    public bool LiftPowerAvailable => LiftPowerSupplied;

    internal bool LiftPowerSupplied =>
        ULS_PowerSupplyMapComponent.AllControllersPowered || powerSupplyState == ULS_PowerSupplyState.Supplied;

    internal void SyncPowerOverlay()
    {
        if (!Spawned)
        {
            return;
        }

        powerOverlaySyncPending = false;
        Map.overlayDrawer.Disable(this, ref needsPowerOverlayHandle);
        if (!LiftPowerSupplied)
        {
            needsPowerOverlayHandle = Map.overlayDrawer.Enable(this, OverlayTypes.NeedsPower);
        }
    }

    internal bool NeedsPowerOverlayShown => needsPowerOverlayHandle.HasValue;

    internal void HideNeedsPowerOverlayForGuard()
    {
        Map?.overlayDrawer.Disable(this, ref needsPowerOverlayHandle);
    }

    private void AppendPowerInspectLine(StringBuilder sb)
    {
        ULS_PowerBlock block = powerBlock;
        if (block != null && powerSupplyState is ULS_PowerSupplyState.Supplied or ULS_PowerSupplyState.OverCapacity)
        {
            AppendInspectLine(sb, "ULS_Inspect_Power_Supplied".Translate(block.controllerCount, block.capacity));
            return;
        }

        AppendInspectLine(sb, "ULS_Inspect_Power_NoDrive".Translate());
    }
}
