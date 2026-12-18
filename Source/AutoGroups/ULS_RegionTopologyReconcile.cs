namespace Universal_Lift_Structure;

internal sealed class ULS_RegionTopologyReconcile
{
    private readonly ULS_ControllerGroupMapComponent groupComp;

    internal ULS_RegionTopologyReconcile(ULS_ControllerGroupMapComponent groupComp)
    {
        this.groupComp = groupComp;
    }

    private ULS_RefreshGate regionReconcileGate;

    internal void TickRegionTopologyReconcile()
    {
        if (groupComp.map == null || groupComp.map.regionGrid == null)
        {
            return;
        }

        regionReconcileGate ??= new ULS_RefreshGate(groupComp.map.uniqueID * 131);
        if (!regionReconcileGate.Due(fast: false))
        {
            return;
        }

        foreach (Building_LiftController controller in groupComp.allControllers)
        {
            if (controller is not { Spawned: true })
            {
                continue;
            }

            if (controller.HasLoweredSettlementWork && groupComp.LoweredSettlement.AddCandidate(controller))
            {
                ULS_LogText.ReportOnce("ULS_Log_Warning_Internal_GroupMap_LoweredSettlementUnmarked", controller.thingIDNumber ^ 0x5E771E,
                    controller.Position, controller);
            }

            IntVec3 cell = controller.Position;
            if (controller.PassageFactsStale(out string factsDetail))
            {
                ULS_LogText.ReportOnce("ULS_Log_Warning_Internal_GroupMap_PassageFactsStale", controller.thingIDNumber ^ 0x51A7E0,
                    controller, cell, factsDetail);
                controller.NotifyPassageCoverageChanged();
            }

            if (controller.AttachedLiftRun is { } run)
            {
                int progress = Building_LiftController.ComputePassageProgress(run, Find.TickManager.TicksGame);
                if (controller.PassageProgress != progress)
                {
                    ULS_LogText.ReportOnce("ULS_Log_Warning_Internal_GroupMap_PassageProgressStale",
                        controller.thingIDNumber ^ 0x5A7711, controller, cell, controller.PassageProgress, progress);
                    controller.UpdatePassageProgress(progress);
                    ULS_AutoGroupPathing.NotifyPassageChangedForController(groupComp.map, controller);
                }
            }

            if (controller.CachedPassage is { } cached && !cached.Matches(ULS_PassageRules.Compute(
                    groupComp.map, cell, controller, groupComp.map.GetComponent<ULS_AutoGroupMapComponent>())))
            {
                ULS_LogText.ReportOnce("ULS_Log_Warning_Internal_GroupMap_PassageCacheStale",
                    controller.thingIDNumber ^ 0x5A7712, controller, cell);
                controller.InvalidatePassage();
                ULS_AutoGroupPathing.NotifyPassageChangedForController(groupComp.map, controller);
            }

            Region region = groupComp.map.regionGrid.GetRegionAt_NoRebuild_InvalidAllowed(cell);
            if (region is { valid: true })
            {
                RegionType expected = RegionTypeUtility.GetExpectedRegionType(cell, groupComp.map);
                if (region.type != expected)
                {
                    ULS_CellPassage passage = ULS_PassageRules.Evaluate(groupComp.map, cell);
                    ULS_LogText.ReportOnce("ULS_Log_Warning_Internal_GroupMap_RegionTypeMismatch", controller.thingIDNumber ^ 0x7E61A0,
                        controller, cell, region.type, expected,
                        passage.phase, passage.structureClass, passage.groupKind, passage.halfOpen,
                        (object)(groupComp.map.edificeGrid[cell]?.def.defName) ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_None"),
                        (object)(controller.PassageLoweredDef?.defName) ?? ULS_LogText.Fragment("ULS_Log_Frag_Common_Empty"),
                        controller.LiftGateStateForGuard());
                    ULS_AutoGroupPathing.DirtyPathingForController(groupComp.map, controller);
                }
            }

            if (ULS_VehicleCompatHooks.ReconcileRegionTypeAt?.Invoke(groupComp.map, cell) is { } vehicleDetail)
            {
                ULS_LogText.ReportOnce("ULS_Log_Warning_Internal_GroupMap_VehicleRegionMismatch", controller.thingIDNumber ^ 0x0EC1A0,
                    controller, cell, vehicleDetail);
            }
        }
    }
}
