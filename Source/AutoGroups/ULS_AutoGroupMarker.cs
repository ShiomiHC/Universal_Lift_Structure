namespace Universal_Lift_Structure;

public class CompProperties_ULS_AutoGroupMarker : CompProperties
{
    public int maxRadius = 2;

    public int toggleCooldownTicks = 60;

    public CompProperties_ULS_AutoGroupMarker()
    {
        compClass = typeof(ULS_AutoGroupMarker);
    }
}

public class ULS_AutoGroupMarker : ThingComp
{
    public CompProperties_ULS_AutoGroupMarker Props => (CompProperties_ULS_AutoGroupMarker)props;

    private const float AutoGroupGizmoOrder = 1f;

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        foreach (Gizmo gizmo in base.CompGetGizmosExtra())
        {
            yield return gizmo;
        }

        if (parent is not Building_LiftController self || parent.Map == null)
        {
            yield break;
        }

        Map map = parent.Map;
        IReadOnlyList<Building_LiftController> selectedControllers = ULS_Selection.SelectedControllers();
        if (selectedControllers.Count == 0)
        {
            selectedControllers = new[] { self };
        }

        if (selectedControllers[0] != self)
        {
            yield break;
        }

        foreach (var t in selectedControllers)
        {
            if (t?.Faction != Faction.OfPlayer)
            {
                yield break;
            }
        }

        ULS_AutoGroupMapComponent autoGroupComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoGroupComp == null)
        {
            yield break;
        }

        IReadOnlyList<Building_LiftController> expandedList = selectedControllers;
        HashSet<int> groupIds = new HashSet<int>();
        bool allAreAutoGroup = true;

        foreach (var controller in expandedList)
        {
            if (controller != null && controller.Map == map && controller.Spawned)
            {
                int groupId = controller.ControllerGroupId;
                if (!autoGroupComp.TryGetGroupKind(groupId, out _))
                {
                    allAreAutoGroup = false;
                    break;
                }

                groupIds.Add(groupId);
            }
        }

        if (!allAreAutoGroup || groupIds.Count <= 0)
        {
            yield break;
        }

        HashSet<int> sensingGroupIds = new(groupIds.Where(id => IsSensing(autoGroupComp, id)));
        if (TryResolveUniformPawnFilter(autoGroupComp, sensingGroupIds, out ULS_GroupFilterView currentView,
                out bool mixedTypes))
        {
            string labelText = !mixedTypes
                ? ULS_PawnFilters.Resolve(currentView.uid).Label
                : "ULS_Gizmo_AutoGroup_PawnFilter_Mixed".Translate().ToString();

            List<Color> cardColors = FilterCardColors(autoGroupComp, sensingGroupIds);
            yield return new Command_ULS_DetectionTarget(cardColors[0], cardColors.Count > 1 ? cardColors[1] : null)
            {
                Order = AutoGroupGizmoOrder,
                defaultLabel = "ULS_Gizmo_AutoGroup_PawnFilter".Translate(labelText),
                defaultDesc = "ULS_Gizmo_AutoGroup_PawnFilter_Desc".Translate(),
                action = delegate { ShowPawnFilterMenu(expandedList, sensingGroupIds, currentView, mixedTypes); }
            };
        }

        HashSet<ULS_PassageGroupKind> kinds = SelectedGroupKinds(autoGroupComp, groupIds);
        string modeText = kinds.Count == 1 ? ModeLabel(kinds.First()) : "ULS_Gizmo_AutoGroup_Mode_Mixed".Translate().ToString();
        yield return new Command_ULS_MenuButton
        {
            Order = AutoGroupGizmoOrder,
            defaultLabel = "ULS_Gizmo_AutoGroup_Mode".Translate(modeText),
            defaultDesc = "ULS_Gizmo_AutoGroup_Mode_Desc".Translate(),
            icon = ModeButtonIcon(kinds),
            action = delegate { ShowModeMenu(expandedList, groupIds); }
        };
    }

    private static List<(ULS_PawnFilter filter, bool saveOnly)> MenuEntries()
    {
        List<(ULS_PawnFilter filter, bool saveOnly)> entries = new();
        entries.AddRange(ULS_PawnFilters.Presets.Select(f => (f, false)));
        entries.AddRange(ULS_PawnFilters.Library.OrderBy(f => f.Label).Select(f => (f, false)));
        if (ULS_PawnFilterGameComponent.Current != null)
        {
            entries.AddRange(ULS_PawnFilterGameComponent.Current.Orphans.Select(f => (f, true)));
        }

        return entries;
    }

    private static List<Color> FilterCardColors(ULS_AutoGroupMapComponent comp, HashSet<int> groupIds)
    {
        Dictionary<string, Color> colorByUid = new();
        foreach (int gid in groupIds)
        {
            if (comp.TryGetGroupFilterView(gid, out ULS_GroupFilterView view))
            {
                colorByUid[view.uid] = view.color;
            }
        }

        if (colorByUid.Count == 0)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_AutoGroup_NoRecordForColor"));
        }

        List<string> menuOrder = MenuEntries().Select(e => e.filter.uid).ToList();
        return colorByUid.Keys
            .OrderBy(uid => MenuIndexOf(menuOrder, uid))
            .Take(2)
            .Select(uid => colorByUid[uid])
            .ToList();
    }

    private static int MenuIndexOf(List<string> menuOrder, string uid)
    {
        int index = menuOrder.IndexOf(uid);
        if (index < 0)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_AutoGroup_FilterNotInMenu", uid));
        }

        return index;
    }

    private static bool TryResolveUniformPawnFilter(
        ULS_AutoGroupMapComponent autoGroupComp,
        HashSet<int> groupIds,
        out ULS_GroupFilterView view,
        out bool mixed)
    {
        view = default;
        mixed = false;
        bool hasView = false;

        foreach (int gid in groupIds)
        {
            if (!autoGroupComp.TryGetGroupFilterView(gid, out ULS_GroupFilterView groupView))
            {
                continue;
            }

            if (!hasView)
            {
                hasView = true;
                view = groupView;
            }
            else if (view.uid != groupView.uid)
            {
                mixed = true;
                break;
            }
        }

        return hasView;
    }

    private static int CollectMenuChoices(ULS_AutoGroupMapComponent comp, HashSet<int> groupIds,
        out bool followsDefault, out HashSet<string> chosenUids)
    {
        followsDefault = false;
        chosenUids = new HashSet<string>();
        foreach (int gid in groupIds)
        {
            if (!comp.TryGetGroupFilterView(gid, out ULS_GroupFilterView view))
            {
                continue;
            }

            if (view.followsDefault)
            {
                followsDefault = true;
            }
            else
            {
                chosenUids.Add(view.uid);
            }
        }

        return chosenUids.Count + (followsDefault ? 1 : 0);
    }

    private static HashSet<ULS_PassageGroupKind> SelectedGroupKinds(ULS_AutoGroupMapComponent comp,
        HashSet<int> groupIds)
    {
        HashSet<ULS_PassageGroupKind> kinds = new();
        foreach (int gid in groupIds)
        {
            if (comp.TryGetGroupKind(gid, out ULS_PassageGroupKind kind))
            {
                kinds.Add(kind);
            }
        }

        return kinds;
    }

    private static readonly ULS_PassageGroupKind[] ModeKinds =
    {
        ULS_PassageGroupKind.Door, ULS_PassageGroupKind.DetectRaise, ULS_PassageGroupKind.DetectLower,
        ULS_PassageGroupKind.Manual
    };

    internal static string ModeLabel(ULS_PassageGroupKind kind) => (kind switch
    {
        ULS_PassageGroupKind.Door => "ULS_Gizmo_AutoGroup_Mode_Door",
        ULS_PassageGroupKind.DetectRaise => "ULS_Gizmo_AutoGroup_Mode_DetectRaise",
        ULS_PassageGroupKind.DetectLower => "ULS_Gizmo_AutoGroup_Mode_DetectLower",
        ULS_PassageGroupKind.Manual => "ULS_Gizmo_AutoGroup_Mode_Manual",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, ULS_LogText.ThrowText("ULS_Log_Throw_Visual_AutoGroup_UnknownMode"))
    }).Translate();

    private static string ModeTipKey(ULS_PassageGroupKind kind) => kind switch
    {
        ULS_PassageGroupKind.Door => "ULS_Gizmo_AutoGroup_Mode_Door_Desc",
        ULS_PassageGroupKind.DetectRaise => "ULS_Gizmo_AutoGroup_Mode_DetectRaise_Desc",
        ULS_PassageGroupKind.DetectLower => "ULS_Gizmo_AutoGroup_Mode_DetectLower_Desc",
        ULS_PassageGroupKind.Manual => "ULS_Gizmo_AutoGroup_Mode_Manual_Desc",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, ULS_LogText.ThrowText("ULS_Log_Throw_Visual_AutoGroup_UnknownMode"))
    };

    private static Texture2D ModeIcon(ULS_PassageGroupKind kind) => kind switch
    {
        ULS_PassageGroupKind.Door => ULS_GizmoTextures.LiftModeDoor,
        ULS_PassageGroupKind.DetectRaise => ULS_GizmoTextures.LiftModeDetectRaise,
        ULS_PassageGroupKind.DetectLower => ULS_GizmoTextures.LiftModeDetectLower,
        ULS_PassageGroupKind.Manual => ULS_GizmoTextures.LiftModeManual,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, ULS_LogText.ThrowText("ULS_Log_Throw_Visual_AutoGroup_UnknownMode"))
    };

    private static Texture2D ModeButtonIcon(HashSet<ULS_PassageGroupKind> kinds)
    {
        if (kinds.Count == 1)
        {
            return ModeIcon(kinds.First());
        }

        return kinds.Contains(ULS_PassageGroupKind.Door)
            ? ULS_GizmoTextures.LiftModeMixedDoor
            : ULS_GizmoTextures.LiftModeMixedDetect;
    }

    private void ShowModeMenu(IReadOnlyList<Building_LiftController> controllers, HashSet<int> groupIds)
    {
        Map map = parent.Map;
        ULS_AutoGroupMapComponent autoGroupComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        List<FloatMenuOption> options = new();
        foreach (ULS_PassageGroupKind kind in ModeKinds)
        {
            ULS_PassageGroupKind target = kind;
            options.Add(new FloatMenuOption(ModeLabel(kind), () =>
                {
                    using var _ = new PooledHashSet<int>(out var liveGroupIds);
                    CollectLiveAutoGroupIds(map, autoGroupComp, controllers, liveGroupIds);
                    foreach (int gid in liveGroupIds)
                    {
                        if (!autoGroupComp.TryGetGroupKind(gid, out ULS_PassageGroupKind current) || current != target)
                        {
                            autoGroupComp.Config.SetGroupMode(gid, target);
                        }
                    }
                }, ModeIcon(kind), Color.white)
            {
                tooltip = ModeTipKey(kind).Translate()
            });
        }

        Find.WindowStack.Add(new FloatMenu(options));
    }

    private void ShowPawnFilterMenu(IReadOnlyList<Building_LiftController> controllers, HashSet<int> groupIds,
        ULS_GroupFilterView current, bool mixed)
    {
        Map map = parent.Map;
        ULS_AutoGroupMapComponent autoGroupComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        List<FloatMenuOption> options = new();

        string defaultTip;
        if (TryUniformGroupKind(autoGroupComp, groupIds, out ULS_PassageGroupKind uniformKind))
        {
            ULS_PawnFilter defaultFilter = ULS_PawnFilters.Resolve(ULS_PawnFilters.DefaultUidFor(uniformKind));
            defaultTip = "ULS_Gizmo_AutoGroup_PawnFilter_FollowDefault_Desc".Translate(
                defaultFilter.Label.Colorize(defaultFilter.color)).ToString();
        }
        else
        {
            defaultTip = "ULS_Gizmo_AutoGroup_PawnFilter_FollowDefaultMixed_Desc".Translate().ToString();
        }

        int distinctChoices = CollectMenuChoices(autoGroupComp, groupIds, out bool followsDefaultChosen,
            out HashSet<string> chosenUids);
        ULS_ChoiceMark ChoiceFor(bool chosen) => !chosen
            ? ULS_ChoiceMark.None
            : (distinctChoices == 1 ? ULS_ChoiceMark.Current : ULS_ChoiceMark.Partial);

        ULS_ChoiceMark defaultChoice = ChoiceFor(followsDefaultChosen);
        string defaultChoiceTip = ULS_PawnFilterMenuIcons.ChoiceTipOf(defaultChoice);
        if (defaultChoiceTip != null)
        {
            defaultTip += "\n\n" + defaultChoiceTip;
        }

        HashSet<ULS_PassageGroupKind> kinds = SelectedGroupKinds(autoGroupComp, groupIds);
        List<(ULS_PawnFilter filter, bool saveOnly)> entries = MenuEntries();
        List<List<(Texture2D icon, string tipKey)>> marks = entries
            .Select(e => ULS_PawnFilterMenuIcons.MarksFor(e.filter, kinds))
            .ToList();
        int slots = marks.Max(m => m.Count);

        options.Add(new FloatMenuOption_ULS_PawnFilter("ULS_Gizmo_AutoGroup_PawnFilter_FollowDefault".Translate(), () => Apply(null),
            null, Color.white, new List<(Texture2D icon, string tipKey)>(), slots, defaultChoice, defaultTip));
        for (int i = 0; i < entries.Count; i++)
        {
            (ULS_PawnFilter filter, bool saveOnly) = entries[i];
            ULS_ChoiceMark choice = ChoiceFor(chosenUids.Contains(filter.uid));
            List<string> tips = new();
            string choiceTip = ULS_PawnFilterMenuIcons.ChoiceTipOf(choice);
            if (choiceTip != null)
            {
                tips.Add(choiceTip);
            }

            tips.AddRange(marks[i].Select(m => m.tipKey.Translate().ToString()));
            if (saveOnly)
            {
                tips.Add("ULS_Gizmo_AutoGroup_PawnFilter_SaveOnly_Desc".Translate());
            }

            options.Add(new FloatMenuOption_ULS_PawnFilter(filter.Label, () => Apply(filter.uid), BaseContent.WhiteTex,
                filter.color, marks[i], slots, choice, string.Join("\n", tips)));
        }

        options.Add(new FloatMenuOption("ULS_Gizmo_AutoGroup_PawnFilter_Manage".Translate() + "...", () =>
            Find.WindowStack.Add(new Dialog_ULS_ManagePawnFilters(mixed ? null : ULS_PawnFilters.Resolve(current.uid)))));
        Find.WindowStack.Add(new FloatMenu(options));

        void Apply(string uid)
        {
            using var _ = new PooledHashSet<int>(out var liveGroupIds);
            CollectLiveAutoGroupIds(map, autoGroupComp, controllers, liveGroupIds);
            foreach (int gid in liveGroupIds)
            {
                if (IsSensing(autoGroupComp, gid))
                {
                    autoGroupComp.Config.SetGroupPawnFilter(gid, uid);
                }
            }
        }
    }

    private static void CollectLiveAutoGroupIds(Map map, ULS_AutoGroupMapComponent comp,
        IReadOnlyList<Building_LiftController> controllers, HashSet<int> into)
    {
        into.Clear();
        foreach (Building_LiftController controller in controllers)
        {
            if (controller is { Spawned: true } && controller.Map == map &&
                comp.TryGetGroupKind(controller.ControllerGroupId, out _))
            {
                into.Add(controller.ControllerGroupId);
            }
        }
    }

    private static bool IsSensing(ULS_AutoGroupMapComponent comp, int groupId) =>
        comp.TryGetGroupKind(groupId, out ULS_PassageGroupKind kind) && kind != ULS_PassageGroupKind.Manual;

    private static bool TryUniformGroupKind(ULS_AutoGroupMapComponent comp, HashSet<int> groupIds,
        out ULS_PassageGroupKind uniformKind)
    {
        uniformKind = ULS_PassageGroupKind.Manual;
        foreach (int gid in groupIds)
        {
            if (!comp.TryGetGroupKind(gid, out ULS_PassageGroupKind kind) ||
                (uniformKind != ULS_PassageGroupKind.Manual && kind != uniformKind))
            {
                return false;
            }

            uniformKind = kind;
        }

        return uniformKind != ULS_PassageGroupKind.Manual;
    }
}
