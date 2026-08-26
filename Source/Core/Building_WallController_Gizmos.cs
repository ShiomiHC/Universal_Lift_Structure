namespace Universal_Lift_Structure;

public partial class Building_WallController
{
    public override IEnumerable<Gizmo> GetGizmos()
    {
        EnsureIdlePowerIfFeatureDisabled();

        foreach (Gizmo gizmo in base.GetGizmos())
        {
            yield return gizmo;
        }


        List<Building_WallController> selectedControllers = GetSelectedControllers();
        if (selectedControllers.Count == 0)
        {
            selectedControllers.Add(this);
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


            if (!anyNotPlayerOwned)
            {
                yield return new Command_Action
                {
                    defaultLabel = "ULS_GroupSetIdWithValue".Translate(controllerGroupId),
                    defaultDesc = "ULS_GroupSetIdDesc".Translate(),
                    icon = ULS_GizmoTextures.SetGroupId,
                    action = delegate { OnGizmoAction_SetGroupId(selectedControllers); }
                };

                yield return new Command_Action
                {
                    defaultLabel = "ULS_SelectGroupControllers".Translate(),
                    defaultDesc = "ULS_SelectGroupControllersDesc".Translate(),
                    icon = ULS_GizmoTextures.SelectLinked,
                    action = delegate { OnGizmoAction_SelectGroupControllers(); }
                };
            }


            if (selectedControllers.Count >= 2 && !anyNotPlayerOwned)
            {
                yield return new Command_Action
                {
                    defaultLabel = "ULS_GroupMergeToPrimary".Translate(),
                    defaultDesc = "ULS_GroupMergeToPrimaryDesc".Translate(),
                    icon = ULS_GizmoTextures.MergeGroups,
                    action = delegate { OnGizmoAction_MergeGroups(selectedControllers); }
                };
            }


            if (!anyNotPlayerOwned && !AnySelectedControllerInMultiCellHiddenGroup(selectedControllers))
            {
                yield return new Command_Action
                {
                    defaultLabel = "ULS_GroupSplitToNew".Translate(),
                    defaultDesc = "ULS_GroupSplitToNewDesc".Translate(),
                    icon = ULS_GizmoTextures.SplitGroup,
                    action = delegate { OnGizmoAction_SplitToNewGroup(selectedControllers); }
                };
            }


            if (!anyNotPlayerOwned && Map != null && GetComp<ULS_AutoGroupMarker>() != null)
            {
                ULS_AutoGroupMapComponent autoGroupComp = Map.GetComponent<ULS_AutoGroupMapComponent>();
                if (autoGroupComp != null)
                {
                    List<Building_WallController> expandedList = new List<Building_WallController>();
                    ExpandSelectedControllersToMultiCellHiddenGroupMembers(Map, selectedControllers, expandedList);
                    HashSet<int> groupIds = new HashSet<int>();
                    bool allAreAutoGroup = true;


                    foreach (var controller in expandedList)
                    {
                        if (controller != null && controller.Map == Map && controller.Spawned)
                        {
                            if (controller.GetComp<ULS_AutoGroupMarker>() == null)
                            {
                                allAreAutoGroup = false;
                                break;
                            }

                            if (controller.ControllerGroupId > 0)
                            {
                                groupIds.Add(controller.ControllerGroupId);
                            }
                        }
                    }


                    if (allAreAutoGroup && groupIds.Count > 0)
                    {
                        CompProperties_ULS_AutoGroupMarker props = GetComp<ULS_AutoGroupMarker>().Props;
                        bool hasType = false;
                        bool mixedTypes = false;
                        ULS_AutoGroupType currentType = ULS_AutoGroupType.Friendly;


                        foreach (int gid in groupIds)
                        {
                            ULS_AutoGroupType groupType =
                                autoGroupComp.GetOrInitGroupFilterType(gid, props.autoGroupType);
                            if (!hasType)
                            {
                                hasType = true;
                                currentType = groupType;
                            }
                            else if (currentType != groupType)
                            {
                                mixedTypes = true;
                                break;
                            }
                        }


                        string labelText = (!mixedTypes)
                            ? (currentType switch
                            {
                                ULS_AutoGroupType.Hostile => "ULS_AutoGroup_Filter_Hostile",
                                ULS_AutoGroupType.Friendly => "ULS_AutoGroup_Filter_Friendly",
                                _ => "ULS_AutoGroup_Filter_Neutral",
                            }).Translate()
                            : "ULS_AutoGroup_Filter_Mixed".Translate();

                        yield return new Command_Action
                        {
                            defaultLabel = "ULS_AutoGroup_FilterWithValue".Translate(labelText),
                            defaultDesc = "ULS_AutoGroup_FilterDesc".Translate(),
                            icon = ULS_GizmoTextures.SetAutoGroupFilter,
                            action = delegate { OnGizmoAction_SetAutoGroupFilter(groupIds); }
                        };

                        bool hasDefenseState = false;
                        bool mixedMode = false;
                        bool currentDefense = false;

                        foreach (int gid in groupIds)
                        {
                            bool defense = autoGroupComp.IsDefenseMode(gid);
                            if (!hasDefenseState)
                            {
                                hasDefenseState = true;
                                currentDefense = defense;
                            }
                            else if (currentDefense != defense)
                            {
                                mixedMode = true;
                                break;
                            }
                        }

                        string modeLabel = mixedMode
                            ? "ULS_AutoGroup_Mode_Mixed".Translate()
                            : (currentDefense
                                ? "ULS_AutoGroup_Mode_Defense".Translate()
                                : "ULS_AutoGroup_Mode_Door".Translate());

                        yield return new Command_Action
                        {
                            defaultLabel = modeLabel,
                            defaultDesc = "ULS_AutoGroup_ModeDesc".Translate(),
                            icon = ULS_GizmoTextures.ToggleInvertedMode,
                            action = delegate { OnGizmoAction_ToggleDefenseMode(groupIds); }
                        };
                    }
                }
            }
        }

        if (GetComp<ULS_AutoGroupMarker>() != null)
        {
            yield break;
        }


        Command_Action raiseCommand = new Command_Action
        {
            defaultLabel = "ULS_RaiseGroup".Translate(),
            defaultDesc = "ULS_RaiseGroupDesc".Translate(),
            icon = ULS_GizmoTextures.RaiseGroup,
            action = GizmoRaiseGroupCommandAction
        };

        if (!IsGizmoCacheValid)
        {
            RefreshGizmoCache();
        }

        if (cachedRaiseDisableReason != GizmoDisableReason.None)
        {
            raiseCommand.Disable(GetDisableReasonString(cachedRaiseDisableReason, cachedGroupMaxSizeArg));
        }

        yield return raiseCommand;

        // lowerButtonOnController：控制器本体降下入口，供其他 Mod Postfix GetGizmos
        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        if (settings is { lowerButtonOnController: true } && Faction == Faction.OfPlayer)
        {
            LiftControlMode mode = settings.liftControlMode;
            Command_Action lowerCommand = new()
            {
                defaultLabel = "ULS_LowerGroup".Translate(),
                defaultDesc = "ULS_LowerGroupDesc".Translate(),
                icon = ULS_GizmoTextures.LowerGroup,
                action = () =>
                {
                    if (mode is LiftControlMode.Remote)
                    {
                        GizmoLowerGroup(Position);
                    }
                    else
                    {
                        SetWantedLiftAction(ULS_LiftActionRequest.Lower, Position);
                    }
                }
            };

            if (!CanLowerSingleCellBuilding(out string disableReason))
            {
                lowerCommand.Disable(disableReason);
            }

            yield return lowerCommand;
        }

        if (WantedLiftAction != ULS_LiftActionRequest.None &&
            settings is { liftControlMode: not LiftControlMode.Remote })
        {
            Command_Action cancelCommand = new Command_Action
            {
                defaultLabel = "ULS_CancelLift".Translate(),
                defaultDesc = "ULS_CancelLiftDesc".Translate(),
                icon = TexCommand.ClearPrioritizedWork,
                action = delegate
                {
                    CancelLiftAction();
                }
            };
            yield return cancelCommand;
        }
    }


    public void GizmoRaiseGroup()
    {
        SetGroupExpectedLiftAction(ULS_LiftActionRequest.Raise, IntVec3.Invalid);
        TryRaiseGroup(showMessage: true);
        NotifyGroupIntentIssued();
    }


    private void GizmoRaiseGroupCommandAction()
    {
        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        LiftControlMode controlMode = settings?.liftControlMode ?? LiftControlMode.Remote;

        if (settings is { enableLiftPower: true } && !IsReadyForLiftPower())
        {
            return;
        }

        if (controlMode == LiftControlMode.Remote)
        {
            GizmoRaiseGroup();
        }
        else
        {
            SetWantedLiftAction(ULS_LiftActionRequest.Raise, IntVec3.Invalid);
        }

        RefreshGizmoCache();
    }


    public void GizmoLowerGroup(IntVec3 startCell)
    {
        SetGroupExpectedLiftAction(ULS_LiftActionRequest.Lower, startCell);
        TryLowerGroup(startCell, showMessage: true);
        NotifyGroupIntentIssued();
        RefreshGizmoCache();
    }


    // 写预期而不发令：发令由紧随其后的直接调用完成，执行器只负责补发
    private void SetGroupExpectedLiftAction(ULS_LiftActionRequest action, IntVec3 lowerStartCell)
    {
        if (controllerGroupId >= 1)
        {
            Map?.GetComponent<ULS_ControllerGroupMapComponent>()
                ?.SetExpectedLiftAction(controllerGroupId, action, lowerStartCell);
        }
    }


    private void NotifyGroupIntentIssued()
    {
        if (controllerGroupId >= 1)
        {
            Map?.GetComponent<ULS_ControllerGroupMapComponent>()
                ?.NotifyGroupIntentIssuedExternally(controllerGroupId);
        }
    }


    public void GizmoLowerFromBuilding(Building building, IntVec3 controllerCell)
    {
        GizmoLowerGroup(controllerCell);
    }

    private void OnGizmoAction_SetGroupId(List<Building_WallController> selectedControllers)
    {
        Map mapLocal = Map;
        if (mapLocal == null) return;
        ULS_ControllerGroupMapComponent groupComp =
            mapLocal.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp != null)
        {
            Find.WindowStack.Add(new ULS_Dialog_SetControllerGroupId(controllerGroupId,
                delegate(int newGroupId)
                {
                    List<Building_WallController> expandedList = new List<Building_WallController>();
                    ExpandSelectedControllersToMultiCellHiddenGroupMembers(mapLocal,
                        selectedControllers, expandedList);
                    if (!ULS_AutoGroupUtility.CanAssignControllersToGroup(mapLocal, expandedList,
                            newGroupId, out string rejectKey))
                    {
                        MessageReject(rejectKey, this);
                    }
                    else
                    {
                        List<IntVec3> cellsToAssign = new List<IntVec3>();
                        foreach (var controller in expandedList)
                        {
                            if (controller != null && controller.Map == mapLocal &&
                                controller.Spawned)
                            {
                                cellsToAssign.Add(controller.Position);
                            }
                        }

                        if (groupComp.AssignControllerCellsToGroup(cellsToAssign, newGroupId, out string assignRejectKey))
                        {
                            mapLocal.GetComponent<ULS_AutoGroupMapComponent>()?.NotifyAutoGroupsDirty();

                            foreach (var ctrl in expandedList)
                            {
                                ctrl?.RefreshGizmoCache();
                            }
                        }
                        else
                        {
                            MessageReject(assignRejectKey, this);
                        }
                    }
                }));
        }
    }

    private void OnGizmoAction_MergeGroups(List<Building_WallController> selectedControllers)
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
            groupComp.RegisterOrUpdateController(this);
        }

        bool primaryIsAuto = ULS_AutoGroupUtility.IsAutoGroup(map, primaryGroupId);
        List<Building_WallController> expandedList = new List<Building_WallController>();
        ExpandSelectedControllersToMultiCellHiddenGroupMembers(map, selectedControllers, expandedList);
        HashSet<int> mergedGroupIds = new HashSet<int>();


        foreach (var controller in expandedList)
        {
            if (controller != null && controller.Map == map && controller.Spawned)
            {
                int groupId = controller.ControllerGroupId;
                if (groupId >= 1 && groupId != primaryGroupId && mergedGroupIds.Add(groupId))
                {
                    bool isAuto = ULS_AutoGroupUtility.IsAutoGroup(map, groupId);
                    if (primaryIsAuto != isAuto)
                    {
                        MessageReject("ULS_AutoGroup_MixAutoAndManual", this);
                        return;
                    }

                    groupComp.MergeGroups(primaryGroupId, groupId);
                }
            }
        }

        map.GetComponent<ULS_AutoGroupMapComponent>()?.NotifyAutoGroupsDirty();

        foreach (var ctrl in expandedList)
        {
            ctrl?.RefreshGizmoCache();
        }
    }

    private void OnGizmoAction_SplitToNewGroup(List<Building_WallController> selectedControllers)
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

                map.GetComponent<ULS_AutoGroupMapComponent>()?.NotifyAutoGroupsDirty();

                foreach (var ctrl in selectedControllers)
                {
                    ctrl?.RefreshGizmoCache();
                }
            }
        }
    }

    private void OnGizmoAction_SetAutoGroupFilter(HashSet<int> groupIds)
    {
        ULS_AutoGroupMapComponent autoGroupComp = Map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoGroupComp == null) return;

        List<FloatMenuOption> options = new List<FloatMenuOption>();
        AddOption(ULS_AutoGroupType.Friendly, "ULS_AutoGroup_SetFilter_Friendly");
        AddOption(ULS_AutoGroupType.Hostile, "ULS_AutoGroup_SetFilter_Hostile");
        AddOption(ULS_AutoGroupType.Neutral, "ULS_AutoGroup_SetFilter_Neutral");
        Find.WindowStack.Add(new FloatMenu(options));


        void AddOption(ULS_AutoGroupType type, string labelKey)
        {
            options.Add(new FloatMenuOption(labelKey.Translate(), delegate
            {
                foreach (int gid in groupIds)
                {
                    autoGroupComp.SetGroupFilterType(gid, type);
                }
            }));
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
            cells == null || cells.Count == 0) return;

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

    private void OnGizmoAction_ToggleDefenseMode(HashSet<int> groupIds)
    {
        ULS_AutoGroupMapComponent autoGroupComp = Map?.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoGroupComp == null) return;

        bool targetDefense = false;
        foreach (int gid in groupIds)
        {
            if (!autoGroupComp.IsDefenseMode(gid))
            {
                targetDefense = true;
                break;
            }
        }

        foreach (int gid in groupIds)
        {
            autoGroupComp.SetDefenseMode(gid, targetDefense);
        }

        foreach (int gid in groupIds)
        {
            autoGroupComp.ForceProcessAutoGroup(gid);
        }
    }
}