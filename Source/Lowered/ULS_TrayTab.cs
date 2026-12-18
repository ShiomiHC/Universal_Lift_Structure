namespace Universal_Lift_Structure;

internal enum ULS_TrayButton { None, Current, Switch, Disabled, Cancel, Locked }

internal sealed class ULS_TrayTab
{
    internal readonly Building_LiftController selected;
    internal readonly ULS_GroupTrayState state;
    internal readonly ULS_TrayTabState ui;
    internal readonly ULS_TrayLayout layout;
    internal readonly List<ULS_TrayStats> stats;
    internal readonly ULS_ControllerGroupMapComponent groups;
    private readonly Map map;
    internal readonly int id;
    internal readonly int target;
    internal readonly HashSet<int> occupied;
    private readonly bool authorized;
    private readonly int due;
    internal bool Writable => state != null && selected.Faction == Faction.OfPlayer;
    internal bool Developer => Writable && !ui.editing && DebugSettings.ShowDevGizmos;
    internal bool CanAuthorize => Developer && target >= 0 && !authorized;
    internal bool Preview => target < 0 && UniversalLiftStructureMod.Settings.confirmLowerRoofCollapse && !groups.Commands.AtLoweredRest(id);

    internal ULS_TrayTab(Building_LiftController selected, ULS_GroupTrayState state, ULS_TrayTabState ui,
        ULS_TrayLayout layout, List<ULS_TrayStats> stats)
    {
        this.selected = selected;
        this.state = state;
        this.ui = ui;
        this.layout = layout;
        this.stats = stats;
        id = selected.ControllerGroupId;
        map = selected.Map;
        groups = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (ui.editing) occupied = ULS_GroupTrays.OccupiedTrays(map, id);
        if (state == null || !groups.Intents.TryGetTraySwitch(id, out target, out authorized, out due)) target = -1;
    }

    internal ULS_TrayButton Button(ULS_TrayStats tray)
    {
        if (ui.editing || state.removing.ContainsKey(tray.tray)) return ULS_TrayButton.None;
        if (!tray.Ready) return ULS_TrayButton.Locked;
        if (!Writable) return ULS_TrayButton.None;
        if (tray.tray == state.currentTray) return ULS_TrayButton.Current;
        if (tray.tray == target) return ULS_TrayButton.Cancel;
        return groups.Commands.EvaluateGroupIdentity(id).ok ? ULS_TrayButton.Switch : ULS_TrayButton.Disabled;
    }

    internal string Status(out bool blocked)
    {
        blocked = false;
        if (target < 0) return string.Empty;
        if (due >= 0) return "ULS_Inspect_TrayTab_Status_Switching".Translate();
        ULS_GroupLiftVerdict verdict;
        if (!authorized)
        {
            if (groups.Intents.GetGroupPendingState(id, out verdict) != ULS_GroupPendingState.Blocked)
                return "ULS_Inspect_TrayTab_Status_WaitingOperator".Translate();
        }
        else if ((verdict = groups.GetGroupLowerVerdict(id)).ok)
            return "ULS_Inspect_TrayTab_Status_WaitingLower".Translate();
        blocked = true;
        return "ULS_Inspect_Rejected_Lower".Translate(ULS_GroupLiftVerdictText.ReasonText(verdict));
    }

    internal void Switch(int tray)
    {
        if (!Writable) return;
        if (Preview)
        {
            int count = ULS_RoofCollapsePrediction.WouldCollapse(map, ULS_LowerRoofPreview.FootprintOf(map, [selected])).Count;
            if (count > 0)
            {
                Find.WindowStack.Add(new Dialog_ULS_ConfirmWithMute("ULS_Dialog_Roof_LowerCollapse_Confirm".Translate(count),
                    () => Request(tray, false), () =>
                    {
                        ULS_SettingsEffects.Mutate(s => s.confirmLowerRoofCollapse = false);
                        UniversalLiftStructureMod.Settings.Write();
                    }));
                return;
            }
        }
        Request(tray, false);
    }

    internal void Request(int tray, bool dev)
    {
        var result = selected.RequestTraySwitch(tray, out var verdict, devCommand: dev);
        groups.TrayTab.Invalidate();
        if (result != ULS_TraySwitchRequestResult.Rejected || verdict == null) return;
        string reason = ULS_GroupLiftVerdictText.ReasonText(verdict);
        if (!reason.NullOrEmpty())
            Messages.Message(dev ? "ULS_Dev_Group_TrayRejected".Translate(reason) : "ULS_Inspect_TrayTab_SwitchRejected".Translate(reason),
                MessageTypeDefOf.RejectInput, historical: false);
    }

    internal List<FloatMenuOption> DevOptions()
    {
        return
        [
            Option("ULS_Dev_Group_AddTray", state.trays.Count < ULS_GroupTrays.MaxTrays, tab => tab.AddTray()),
            Option("ULS_Dev_Group_FillTrays", state.NeedsFill, tab => tab.FillTrays()),
            Option("ULS_Dev_Group_FinishTrayRemoval", state.removing.Count > 0, tab => tab.FinishRemovals()),
            Option("ULS_Dev_Group_StartTraySwitch", CanAuthorize, tab =>
            {
                if (tab.CanAuthorize) tab.Request(tab.target, true);
            })
        ];

        FloatMenuOption Option(string key, bool enabled, Action<ULS_TrayTab> action) => new(key.Translate(), !enabled ? null : () =>
        {
            if (selected.Spawned) action(groups.TrayTab.Read(selected));
        });
    }

    private void FillTrays()
    {
        if (!Developer) return;
        ULS_GroupTrays.FillTrays(map, id);
        groups.TrayTab.Invalidate();
    }

    private void FinishRemovals()
    {
        if (!Developer) return;
        ULS_GroupTrays.FinishRemovals(map, id);
        groups.TrayTab.Invalidate();
    }

    internal void AddTray()
    {
        if (!Developer) return;
        if (state.trays.Count >= ULS_GroupTrays.MaxTrays)
            Messages.Message("ULS_Dev_Group_TrayRejected".Translate(MaxTip), MessageTypeDefOf.RejectInput, historical: false);
        else ULS_GroupTrays.AddTrayToGroup(map, id, ULS_GroupTrays.NextFreeTray(map, id));
        groups.TrayTab.Invalidate();
    }

    private static string MaxTip => "ULS_Inspect_TrayTab_ExpandRejected_MaxTrays".Translate(ULS_GroupTrays.MaxTrays);

    internal ULS_TrayExpandBlock? Expansion(ULS_TrayStats fill, out string tip)
    {
        tip = null;
        if (!Writable || ui.editing || (fill == null ? state.NeedsFill : state.removing.ContainsKey(fill.tray) || fill.Unordered == 0)) return null;
        var block = fill == null ? ULS_GroupTrayExpansion.EvaluateNewTray(map, id, out var plan) :
            ULS_GroupTrayExpansion.EvaluateFill(map, id, fill.tray, out plan);
        switch (block)
        {
            case ULS_TrayExpandBlock.ResearchMissing:
                tip = "ULS_Inspect_TrayTab_ExpandRejected_ResearchMissing".Translate(ULS_TrayExpansionDefOf.ULS_MultiTray.LabelCap);
                break;
            case ULS_TrayExpandBlock.MaxTrays:
                tip = MaxTip;
                break;
            case ULS_TrayExpandBlock.None:
                string material = plan.members[0].TrayExpansionCost.material.LabelCap;
                tip = (fill == null
                        ? "ULS_Inspect_TrayTab_Expand_Desc".Translate(plan.tray + 1)
                        : "ULS_Inspect_TrayTab_Fill_Desc".Translate(plan.Count))
                    + "\n" + "ULS_Inspect_TrayTab_ExpandCost".Translate(plan.Count, plan.perController?.ToString() ?? "—", plan.total, material);
                break;
            default: return null;
        }
        return block;
    }

    internal void Move(int from, int to)
    {
        if (Writable && ui.editing) ULS_GroupTrays.Reorder(map, id, state.display, from, to);
    }

    internal ULS_TrayStats Stats(int tray) => stats.Find(s => s.tray == tray);

    internal void Order(int? fill)
    {
        if (fill is int tray) ULS_GroupTrayExpansion.OrderFill(map, id, tray);
        else ULS_GroupTrayExpansion.OrderNewTray(map, id);
        groups.TrayTab.Invalidate();
    }

    internal void CancelOrders(int tray)
    {
        ULS_GroupTrayExpansion.Cancel(map, id, tray);
        groups.TrayTab.Invalidate();
    }

    internal static string RemoveTip(ULS_TrayStats tray)
    {
        List<string> parts = new();
        if (tray.owned > 0) parts.Add("ULS_Inspect_TrayTab_Remove_Desc".Translate());
        if (tray.ordered > 0) parts.Add("ULS_Inspect_TrayTab_RemoveUnfinished_Desc".Translate());
        return string.Join("\n", parts);
    }

    internal string CountTip(ULS_TrayStats tray)
    {
        List<string> parts = ["ULS_Inspect_TrayTab_Locked_Desc".Translate(tray.Missing)];
        if (tray.Unordered > 0 && tray.ordered > 0) parts.Add("ULS_Inspect_TrayTab_NoOrder".Translate(tray.Unordered));
        if (tray.ordered > 0)
            parts.Add("ULS_Inspect_TrayTab_Delivered".Translate(selected.TrayExpansionCost.material.LabelCap, tray.delivered, tray.required));
        if (tray.noMaterial + tray.noReach > 0)
        {
            string reason = "ULS_Inspect_TrayTab_Blocked".Translate();
            if (tray.noMaterial > 0) reason += "\n" + "ULS_Inspect_TrayTab_Blocked_NoMaterial".Translate(tray.noMaterial);
            if (tray.noReach > 0) reason += "\n" + "ULS_Inspect_TrayTab_Blocked_NoReach".Translate(tray.noReach);
            parts.Add(reason);
        }
        parts.Add(("(" + "ClickToJumpToProblem".Translate() + ")").Colorize(Color.gray));
        return string.Join("\n\n", parts);
    }

    internal void Cycle(int tray, bool backwards)
    {
        List<Building_LiftController> missing = new();
        ULS_GroupTrays.CollectMissingMembers(map, id, tray, missing);
        if (missing.Count == 0) return;
        int index = ui.cycle.GetValueOrDefault(tray, -1) + (backwards ? -1 : 1);
        ui.cycle[tray] = index;
        CameraJumper.TryJumpAndSelect(missing[GenMath.PositiveMod(index, missing.Count)]);
    }
}
