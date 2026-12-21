namespace Universal_Lift_Structure;

public partial class Building_LiftController
{
    public override IEnumerable<Gizmo> GetGizmos()
    {
        HashSet<Designator> yieldedDropdowns = null;
        foreach (Gizmo gizmo in base.GetGizmos())
        {
            if (gizmo is Designator_Build { PlacingDef: ThingDef { designatorDropdown: not null } placingDef }
                && def.building.relatedBuildCommands?.Contains(placingDef) == true)
            {
                var root = (Designator_Dropdown)BuildCopyCommandUtility.FindAllowedDesignatorRoot(placingDef);
                yieldedDropdowns ??= new HashSet<Designator>();
                if (yieldedDropdowns.Add(root))
                {
                    yield return root;
                }

                continue;
            }

            yield return gizmo;
        }


        IReadOnlyList<Building_LiftController> selectedControllers = ULS_Selection.SelectedControllers();
        if (selectedControllers.Count == 0)
        {
            selectedControllers = new[] { this };
        }


        if (selectedControllers.Count <= 0 || selectedControllers[0] == this)
        {
            bool anyNotPlayerOwned = false;
            foreach (var t in selectedControllers)
            {
                if (t?.Faction != Faction.OfPlayer)
                {
                    anyNotPlayerOwned = true;
                    break;
                }
            }

            foreach (Gizmo gizmo in GroupManagementGizmos(selectedControllers, anyNotPlayerOwned))
            {
                yield return gizmo;
            }

            if (DebugSettings.ShowDevGizmos && Map != null)
            {
                foreach (Gizmo gizmo in DevGroupGizmos(selectedControllers))
                {
                    yield return gizmo;
                }
            }
        }

        if (ULS_AutoGroupUtility.IsSensorDriven(this))
        {
            yield break;
        }

        foreach (Gizmo gizmo in LiftGizmos())
        {
            yield return gizmo;
        }
    }

    private IEnumerable<Gizmo> GroupManagementGizmos(IReadOnlyList<Building_LiftController> selected,
        bool anyNotPlayerOwned)
    {
        bool busy = SelectedGroupsBusy(selected, out string busyKey);
        string busyReason = busy ? busyKey.Translate() : null;

        if (!anyNotPlayerOwned)
        {
            Command_ULS_SetGroupId setGroupId = new Command_ULS_SetGroupId(controllerGroupId)
            {
                defaultLabel = "ULS_Gizmo_Group_SetNumber".Translate(),
                defaultDesc = "ULS_Gizmo_Group_SetNumber_Desc".Translate(),
                action = delegate { OnGizmoAction_SetGroupId(selected); }
            };
            if (busy)
            {
                setGroupId.Disable(busyReason);
            }

            yield return setGroupId;
        }


        if (!anyNotPlayerOwned)
        {
            Command_Action splitToNew = new Command_Action
            {
                defaultLabel = "ULS_Gizmo_Group_SplitToNew".Translate(),
                defaultDesc = "ULS_Gizmo_Group_SplitToNew_Desc".Translate(),
                icon = ULS_GizmoTextures.SplitGroup,
                action = delegate { OnGizmoAction_SplitToNewGroup(selected); }
            };
            if (busy)
            {
                splitToNew.Disable(busyReason);
            }

            yield return splitToNew;
        }


        if (selected.Count >= 2 && !anyNotPlayerOwned)
        {
            Building_LiftController primary = ULS_Selection.FirstSelectedController();
            Command_Action mergeToPrimary = new Command_Action
            {
                defaultLabel = "ULS_Gizmo_Group_LinkToSelected".Translate(),
                defaultDesc = "ULS_Gizmo_Group_LinkToSelected_Desc".Translate(),
                icon = ULS_GizmoTextures.MergeGroups,
                action = delegate { primary.OnGizmoAction_MergeGroups(selected); },
                onHover = delegate
                {
                    using var projection = ULS_MapDrawing.Enter?.Invoke(primary.Map, false);
                    GenDraw.DrawArrowPointingAt(ULS_MapDrawing.Point(primary.TrueCenter()));
                }
            };
            if (busy)
            {
                mergeToPrimary.Disable(busyReason);
            }

            yield return mergeToPrimary;
        }


        if (!anyNotPlayerOwned)
        {
            yield return new Command_Action
            {
                defaultLabel = "ULS_Gizmo_Group_SelectAllControllers".Translate(),
                icon = ULS_GizmoTextures.SelectLinked,
                action = delegate { OnGizmoAction_SelectGroupControllers(); }
            };
        }


        if (!anyNotPlayerOwned && Map != null)
        {
            yield return new Command_ULS_DisableGroup(
                IsAnchorGroupDisabled,
                target => OnGizmoAction_SetGroupDisabled(ULS_Selection.SelectedControllers(), target),
                Command_ULS_DisableGroup.RoofSupportStructureLabel(Map, controllerGroupId));
        }
    }

    private IEnumerable<Gizmo> DevGroupGizmos(IReadOnlyList<Building_LiftController> selected)
    {
        List<Building_LiftController> commanders = new();
        HashSet<int> seenGroupIds = new();
        foreach (Building_LiftController controller in selected)
        {
            if (controller is { Spawned: true, ControllerGroupId: >= 1 } &&
                seenGroupIds.Add(controller.ControllerGroupId))
            {
                commanders.Add(controller);
            }
        }

        if (commanders.Count == 0)
        {
            yield break;
        }

        ULS_PowerSupplyMapComponent powerComp = Map.GetComponent<ULS_PowerSupplyMapComponent>();
        yield return new Command_Toggle
        {
            defaultLabel = "ULS_Dev_Group_ForcePower".Translate(),
            isActive = () => powerComp.IsDevPowered(commanders[0].ControllerGroupId),
            toggleAction = delegate
            {
                bool target = !powerComp.IsDevPowered(commanders[0].ControllerGroupId);
                foreach (Building_LiftController commander in commanders)
                {
                    powerComp.SetDevPowered(commander.ControllerGroupId, target);
                }
            }
        };

        yield return new Command_Action
        {
            defaultLabel = "ULS_Dev_Group_Raise".Translate(),
            action = delegate
            {
                foreach (Building_LiftController commander in commanders)
                {
                    commander.CommandRaiseGroup(showMessage: true);
                }
            }
        };

        yield return new Command_Action
        {
            defaultLabel = "ULS_Dev_Group_Lower".Translate(),
            action = delegate
            {
                foreach (Building_LiftController commander in commanders)
                {
                    commander.CommandLowerGroup(showMessage: true);
                }
            }
        };
    }

    private IEnumerable<Gizmo> LiftGizmos()
    {
        yield return BuildLiftToggleGizmo(this);
    }


    internal static Command_ULS_LiftToggle BuildLiftToggleGizmo(Building_LiftController controller)
    {
        ULS_LiftActionRequest action = ResolveToggleAction(controller, out bool withdraw);
        ULS_LiftActionRequest wanted = controller.WantedLiftAction;

        Command_ULS_LiftToggle command = new Command_ULS_LiftToggle(controller, action, withdraw)
        {
            Order = -15f,
            defaultLabel = withdraw
                ? (wanted == ULS_LiftActionRequest.Raise
                    ? "ULS_Gizmo_Group_CancelRaise".Translate()
                    : "ULS_Gizmo_Group_CancelLower".Translate())
                : (action == ULS_LiftActionRequest.Lower
                    ? "ULS_Gizmo_Group_Lower".Translate()
                    : "ULS_Gizmo_Group_Raise".Translate()),
            defaultDesc = withdraw
                ? "ULS_Gizmo_Group_CancelLift_Desc".Translate()
                : (action == ULS_LiftActionRequest.Lower
                    ? "ULS_Gizmo_Group_Lower_Desc".Translate()
                    : "ULS_Gizmo_Group_Raise_Desc".Translate()),
            icon = withdraw
                ? TexCommand.ClearPrioritizedWork
                : (action == ULS_LiftActionRequest.Lower
                    ? ULS_GizmoTextures.LowerGroup
                    : ULS_GizmoTextures.RaiseGroup)
        };

        if (withdraw)
        {
            ULS_GroupLiftVerdict identity = controller.GroupComp.Commands.EvaluateGroupIdentity(controller.ControllerGroupId);
            if (!identity.ok)
            {
                command.Disable(GetDisableReasonString(identity));
            }

            return command;
        }

        if (!controller.IsGizmoCacheValid)
        {
            controller.RefreshGizmoCache();
        }

        ULS_GroupLiftVerdict verdict = action == ULS_LiftActionRequest.Lower
            ? controller.CachedLowerVerdict
            : controller.CachedRaiseVerdict;
        if (!verdict.ok)
        {
            command.Disable(GetDisableReasonString(verdict));
        }
        else if (action == ULS_LiftActionRequest.Lower)
        {
            command.onHover = command.DrawLowerRoofPreview;
        }

        return command;
    }

    internal static ULS_LiftActionRequest ResolveToggleAction(Building_LiftController controller, out bool withdraw)
    {
        controller.GetLiftDisplayState(out bool showsLower, out bool inFlight);

        ULS_LiftActionRequest wanted = controller.WantedLiftAction;
        bool hasIntent = wanted is ULS_LiftActionRequest.Raise or ULS_LiftActionRequest.Lower;
        ULS_LiftActionRequest action = hasIntent
            ? (wanted == ULS_LiftActionRequest.Raise ? ULS_LiftActionRequest.Lower : ULS_LiftActionRequest.Raise)
            : (showsLower ? ULS_LiftActionRequest.Lower : ULS_LiftActionRequest.Raise);
        withdraw = hasIntent && !inFlight &&
                   controller.GroupComp?.Intents.IsActionAligned(controller.ControllerGroupId, action) == true;
        return action;
    }


    private static bool SelectedGroupsBusy(IReadOnlyList<Building_LiftController> selected, out string key)
    {
        key = null;
        foreach (Building_LiftController controller in selected)
        {
            if (controller?.Map?.GetComponent<ULS_ControllerGroupMapComponent>() is { } groupComp &&
                groupComp.LiftRuns.HasActiveLiftInGroup(controller.ControllerGroupId))
            {
                key = ULS_GroupMembershipRules.BusyKey;
                return true;
            }

            if (controller?.GroupComp?.Intents.IsTraySwitching(controller.ControllerGroupId) == true)
            {
                key = ULS_GroupMembershipRules.TraySwitchingKey;
            }
        }

        return key != null;
    }

    private void OnGizmoAction_SetGroupId(IReadOnlyList<Building_LiftController> selectedControllers)
    {
        Map mapLocal = Map;
        if (mapLocal == null) return;
        ULS_ControllerGroupMapComponent groupComp =
            mapLocal.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp != null)
        {
            Find.WindowStack.Add(new Dialog_ULS_SetControllerGroupId(controllerGroupId,
                delegate(int newGroupId)
                {
                    List<IntVec3> cellsToAssign = new List<IntVec3>();
                    foreach (var controller in selectedControllers)
                    {
                        if (controller != null && controller.Map == mapLocal &&
                            controller.Spawned)
                        {
                            cellsToAssign.Add(controller.Position);
                        }
                    }

                    if (!groupComp.AssignControllerCellsToGroup(cellsToAssign, newGroupId, out string rejectKey))
                    {
                        MessageReject(rejectKey, this);
                        return;
                    }

                    foreach (var ctrl in selectedControllers)
                    {
                        ctrl?.RefreshGizmoCache();
                    }
                }));
        }
    }

    private void OnGizmoAction_MergeGroups(IReadOnlyList<Building_LiftController> selectedControllers)
    {
        Map map = Map;
        if (map == null) return;
        ULS_ControllerGroupMapComponent groupComp =
            map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null) return;
        int primaryGroupId = controllerGroupId;
        if (primaryGroupId < 1)
        {
            primaryGroupId = groupComp.CreateNewGroupId();
            controllerGroupId = primaryGroupId;
            InvalidatePassage();
            groupComp.RegisterOrUpdateController(this);
            map.GetComponent<ULS_AutoGroupMapComponent>()?.NotifyGroupMembershipChanged(primaryGroupId);
        }

        List<int> sourceGroupIds = new List<int>();
        foreach (var controller in selectedControllers)
        {
            if (controller != null && controller.Map == map && controller.Spawned)
            {
                int groupId = controller.ControllerGroupId;
                if (groupId >= 1 && groupId != primaryGroupId && !sourceGroupIds.Contains(groupId))
                {
                    sourceGroupIds.Add(groupId);
                }
            }
        }

        if (!groupComp.MergeGroups(primaryGroupId, sourceGroupIds, out string rejectKey))
        {
            MessageReject(rejectKey, this);
            return;
        }

        foreach (var ctrl in selectedControllers)
        {
            ctrl?.RefreshGizmoCache();
        }
    }

    private void OnGizmoAction_SplitToNewGroup(IReadOnlyList<Building_LiftController> selectedControllers)
    {
        Map map = Map;
        if (map != null)
        {
            ULS_ControllerGroupMapComponent groupComp =
                map.GetComponent<ULS_ControllerGroupMapComponent>();
            if (groupComp != null)
            {
                int newGroupId = groupComp.CreateNewGroupId();
                List<IntVec3> cellsToAssign = new List<IntVec3>();
                foreach (var controller in selectedControllers)
                {
                    if (controller != null && controller.Map == map && controller.Spawned)
                    {
                        cellsToAssign.Add(controller.Position);
                    }
                }

                if (!groupComp.AssignControllerCellsToGroup(cellsToAssign, newGroupId, out string rejectKey))
                {
                    MessageReject(rejectKey, this);
                    return;
                }

                foreach (var ctrl in selectedControllers)
                {
                    ctrl?.RefreshGizmoCache();
                }
            }
        }
    }

    private void OnGizmoAction_SelectGroupControllers()
    {
        Map map = Map;
        if (map == null) return;

        ULS_ControllerGroupMapComponent groupComp =
            map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null || controllerGroupId < 1) return;

        if (!groupComp.TryGetGroupControllerCells(controllerGroupId, out var cells) ||
            cells.Count == 0) return;

        if (!Event.current.shift)
        {
            Find.Selector.ClearSelection();
        }

        foreach (var cell in cells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out var controller))
            {
                Find.Selector.Select(controller, playSound: false, forceDesignatorDeselect: false);
            }
        }
    }

    private bool IsAnchorGroupDisabled()
    {
        return GroupComp?.IsGroupDisabled(controllerGroupId) == true;
    }

    private void OnGizmoAction_SetGroupDisabled(IReadOnlyList<Building_LiftController> selectedControllers, bool targetDisabled)
    {
        Map map = Map;
        ULS_ControllerGroupMapComponent groupComp = map?.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null)
        {
            return;
        }

        IReadOnlyList<Building_LiftController> expandedList = selectedControllers;

        using var _1 = new PooledHashSet<int>(out var groupIds);
        if (controllerGroupId >= 1)
        {
            groupIds.Add(controllerGroupId);
        }

        foreach (Building_LiftController controller in expandedList)
        {
            if (controller is { Spawned: true } && controller.ControllerGroupId >= 1)
            {
                groupIds.Add(controller.ControllerGroupId);
            }
        }

        foreach (int gid in groupIds)
        {
            groupComp.SetGroupDisabled(gid, targetDisabled);
        }

        RefreshGizmoCache();
    }

    public void GetLiftDisplayState(out bool showsLower, out bool inFlight)
    {
        showsLower = false;
        inFlight = false;

        Map currentMap = Map;
        if (currentMap == null)
        {
            showsLower = LiftPhase == ULS_LiftPhase.Raised;
            inFlight = InLiftProcess;
            return;
        }

        int groupId = controllerGroupId;
        if (groupId < 1 || cachedGroupComp == null ||
            !cachedGroupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> groupCells))
        {
            if (InLiftProcess)
            {
                showsLower = IsRaisingProcess;
                inFlight = true;
                return;
            }

            showsLower = LiftPhase == ULS_LiftPhase.Raised;
            return;
        }

        bool anyRaising = false;
        bool anyLowering = false;
        bool anyRaised = false;
        foreach (IntVec3 cell in groupCells)
        {
            if (!ULS_Utility.TryGetControllerAt(currentMap, cell, out Building_LiftController controller))
            {
                continue;
            }

            if (controller.IsRaisingProcess)
            {
                anyRaising = true;
                break;
            }

            if (controller.InLiftProcess)
            {
                anyLowering = true;
                continue;
            }

            if (controller.LiftPhase == ULS_LiftPhase.Lowered)
            {
                continue;
            }

            anyRaised = true;
        }

        inFlight = anyRaising || anyLowering;
        showsLower = anyRaising || (anyRaised && !anyLowering);
    }

    public static string GetDisableReasonString(ULS_GroupLiftVerdict verdict)
    {
        if (verdict == null || verdict.ok)
        {
            return string.Empty;
        }

        return ULS_GroupLiftVerdictText.ReasonText(verdict);
    }

}
