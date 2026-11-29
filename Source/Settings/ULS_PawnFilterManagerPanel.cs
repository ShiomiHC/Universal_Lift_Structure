using System.Net;
using Verse.Sound;

namespace Universal_Lift_Structure;

internal sealed class ULS_PawnFilterManagerPanel
{
    private const float ListWidth = 200f;
    private const float RowHeight = 32f;
    private const float IconSize = 24f;
    private const float IndentWidth = 24f;
    private const float SwatchSize = 16f;
    private const float ButtonHeight = 30f;
    private const float Gap = 10f;
    private const float EditorPadding = 8f;

    private const float TipWidth = 260f;

    private const int TipMaxLines = 8;

    private static readonly (ULS_FactionBucket bucket, string key, string tipKey, int depth)[] FactionRows =
    {
        (ULS_FactionBucket.PlayerFaction, "ULS_PawnFilter_Faction_Player", "ULS_PawnFilter_Faction_Player_Desc", 0),
        (ULS_FactionBucket.Slave, "Slave", "MedGroupSlavesDesc", 1),
        (ULS_FactionBucket.ColonyPrisoner, "Prisoner", "MedGroupPrisonersDesc", 1),
        (ULS_FactionBucket.OtherFaction, "ULS_PawnFilter_Faction_Other", "ULS_PawnFilter_Faction_Other_Desc", 0),
        (ULS_FactionBucket.NoFaction, "ULS_PawnFilter_Faction_None", "ULS_PawnFilter_Faction_None_Desc", 0)
    };

    private static readonly (ULS_PawnTypeBucket bucket, string key, string tipKey)[] TypeRows =
    {
        (ULS_PawnTypeBucket.Humanlike, "ULS_PawnFilter_Type_Humanlike", "ULS_PawnFilter_Type_Humanlike_Desc"),
        (ULS_PawnTypeBucket.Animal, "AnimalsSection", "ULS_PawnFilter_Type_Animal_Desc"),
        (ULS_PawnTypeBucket.Mechanoid, "ULS_PawnFilter_Type_Mechanoid", "ULS_PawnFilter_Type_Mechanoid_Desc"),
        (ULS_PawnTypeBucket.EntityOrSubhuman, "EntitiesSection", "MedGroupEntitiesDesc")
    };

    private static readonly (ULS_ThreatCondition threat, string key, string tipKey)[] ThreatRows =
    {
        (ULS_ThreatCondition.Any, "ULS_PawnFilter_Threat_Unrestricted", "ULS_PawnFilter_Threat_Unrestricted_Desc"),
        (ULS_ThreatCondition.Hostile, "Hostile", "ULS_PawnFilter_Threat_Hostile_Desc"),
        (ULS_ThreatCondition.ActiveThreat, "ULS_PawnFilter_Threat_ActiveThreat", "ULS_PawnFilter_Threat_ActiveThreat_Desc"),
        (ULS_ThreatCondition.NonHostile, "ULS_PawnFilter_Threat_NonHostile", "ULS_PawnFilter_Threat_NonHostile_Desc")
    };

    internal ULS_PawnFilter selected;
    private Vector2 listScroll;
    private readonly ULS_ScrollListing editorListing = new();
    private readonly ULS_TwoStepButton resetButton = new();

    private List<(ModContentPack pack, string label, string tip, List<ThingDef> races)> raceGroups;

    private const string OtherFoldKey = "ULS_PawnFilter_Type_Other";

    private readonly HashSet<string> foldToggled = new();

    private readonly Dictionary<string, string> clampedTips = new();

    internal ULS_PawnFilterManagerPanel(ULS_PawnFilter selected)
    {
        this.selected = selected;
    }

    internal void Draw(Rect rect)
    {
        if (selected != null)
        {
            selected = ULS_PawnFilters.Resolve(selected.uid);
        }

        string tip = "ULS_PawnFilter_Panel_Intro".Translate();
        float tipHeight = Text.CalcHeight(tip, rect.width);
        Widgets.Label(new Rect(rect.x, rect.y, rect.width, tipHeight), tip);
        rect.yMin += tipHeight + Gap;

        Rect listRect = new(rect.x, rect.y, ListWidth, rect.height);
        Rect editRect = new(listRect.xMax + Gap, rect.y, rect.width - ListWidth - Gap, rect.height);
        DoListing(listRect);

        Widgets.DrawMenuSection(editRect);
        editRect = editRect.ContractedBy(EditorPadding);
        if (selected == null)
        {
            using (new TextBlock(GameFont.Medium, TextAnchor.MiddleCenter, Color.gray))
            {
                Widgets.Label(editRect, "ULS_PawnFilter_Panel_NoneSelected".Translate());
            }

            return;
        }

        DoHeader(new Rect(editRect.x, editRect.y, editRect.width, RowHeight));
        DoEditor(new Rect(editRect.x, editRect.y + RowHeight + Gap, editRect.width,
            editRect.height - RowHeight - Gap));
    }

    internal void DrawResetButton(Rect rect)
    {
        if (!resetButton.Draw(rect, "ULS_Settings_Tab_ResetToDefault".Translate(), "ULS_Settings_Tab_ResetToDefault_Confirm".Translate(),
                "ULS_PawnFilter_Reset_Library_Desc".Translate()))
        {
            return;
        }

        ULS_PawnFilters.ResetLibrary();
    }

    private void DoListing(Rect rect)
    {
        Rect newRect = new(rect.x + Gap, rect.yMax - ButtonHeight, rect.width - Gap * 2f, ButtonHeight);
        Rect sectionRect = new(rect.x, rect.y, rect.width, newRect.y - Gap - rect.y);
        Widgets.DrawMenuSection(sectionRect);
        if (Widgets.ButtonText(newRect, "ULS_PawnFilter_List_New".Translate()))
        {
            selected = ULS_PawnFilters.NewCustom();
            ULS_PawnFilters.NotifyChanged();
        }

        List<ULS_PawnFilter> rows = new(ULS_PawnFilters.Presets);
        rows.AddRange(ULS_PawnFilters.Library.OrderBy(f => f.Label));
        List<ULS_PawnFilter> orphans = ULS_PawnFilterGameComponent.Current?.Orphans.ToList() ?? new();

        Rect outRect = sectionRect.ContractedBy(2f);
        float viewHeight = (rows.Count + orphans.Count + (orphans.Count > 0 ? 1 : 0)) * RowHeight;
        Rect viewRect = new(0f, 0f, outRect.width, viewHeight);
        Widgets.AdjustRectsForScrollView(sectionRect, ref outRect, ref viewRect);
        int slots = ULS_PawnFilterMenuIcons.ListMarkSlots(rows.Concat(orphans));
        Widgets.BeginScrollView(outRect, ref listScroll, viewRect);
        float y = 0f;
        int index = 0;
        foreach (ULS_PawnFilter filter in rows)
        {
            DoRow(new Rect(0f, y, viewRect.width, RowHeight), filter, index++, slots);
            y += RowHeight;
        }

        if (orphans.Count > 0)
        {
            using (new TextBlock(TextAnchor.MiddleLeft, Color.gray))
            {
                Widgets.Label(new Rect(Gap, y, viewRect.width - Gap, RowHeight),
                    "ULS_PawnFilter_SaveOnly_Section".Translate());
            }

            y += RowHeight;
            foreach (ULS_PawnFilter filter in orphans)
            {
                DoRow(new Rect(0f, y, viewRect.width, RowHeight), filter, index++, slots);
                y += RowHeight;
            }
        }

        Widgets.EndScrollView();
    }

    private void DoRow(Rect row, ULS_PawnFilter filter, int index, int slots)
    {
        if (selected == filter)
        {
            Widgets.DrawHighlightSelected(row);
        }
        else if (Mouse.IsOver(row))
        {
            Widgets.DrawHighlight(row);
        }
        else if (index % 2 == 1)
        {
            Widgets.DrawLightHighlight(row);
        }

        Rect swatch = new(row.x + Gap, row.y + (row.height - SwatchSize) / 2f, SwatchSize, SwatchSize);
        Widgets.DrawBoxSolid(swatch, filter.color);
        float markX = swatch.xMax + 4f;
        ULS_PawnFilterMenuIcons.DrawMarks(markX, row,
            ULS_PawnFilterMenuIcons.MarksFor(filter, ULS_PawnFilterMenuIcons.DefaultKinds),
            ULS_PawnFilterMenuIcons.MarkSize, tooltips: true);
        float labelX = markX + ULS_PawnFilterMenuIcons.SlotWidth(slots, ULS_PawnFilterMenuIcons.MarkSize);
        Rect labelRect = new(labelX + 2f, row.y, row.xMax - labelX - 6f, row.height);
        string shown = FitLabel(filter.Label, labelRect.width);
        using (new TextBlock(TextAnchor.MiddleLeft))
        {
            Widgets.Label(labelRect, shown);
        }

        RowTip(labelRect, filter.Label, shown, null);
        if (Widgets.ButtonInvisible(row))
        {
            selected = filter;
        }
    }

    private void DoHeader(Rect rect)
    {
        float y = rect.y + (rect.height - IconSize) / 2f;
        Rect deleteRect = new(rect.xMax - IconSize, y, IconSize, IconSize);
        Rect copyRect = new(deleteRect.x - IconSize - Gap, y, IconSize, IconSize);
        Rect renameRect = new(copyRect.x - IconSize - Gap, y, IconSize, IconSize);
        Rect defaultRect = new(renameRect.x - IconSize - Gap, y, IconSize, IconSize);
        Rect labelRect = new(rect.x, rect.y, defaultRect.x - Gap - rect.x, rect.height);

        string shown;
        using (new TextBlock(GameFont.Medium))
        {
            shown = FitLabel(selected.Label, labelRect.width);
            Widgets.Label(labelRect, shown);
        }

        RowTip(labelRect, selected.Label, shown, null);

        bool readOnly = selected.IsPreset;
        TooltipHandler.TipRegion(copyRect, "ULS_PawnFilter_Header_Copy_Desc".Translate());
        if (ULS_FloatMenuTips.Allowed)
        {
            TooltipHandler.TipRegion(defaultRect, "ULS_PawnFilter_Header_SetDefault_Desc".Translate());
        }

        if (HeaderButton(deleteRect, TexUI.DismissTex, "ULS_PawnFilter_Header_Delete_Desc", readOnly))
        {
            AcceptanceReport allowed = ULS_PawnFilters.CanDelete(selected);
            if (!allowed.Accepted)
            {
                Messages.Message(allowed.Reason, MessageTypeDefOf.RejectInput, false);
            }
            else if (Input.GetKey(KeyCode.LeftControl))
            {
                DoDelete();
            }
            else
            {
                Find.WindowStack.Add(DeleteConfirmWindow());
            }
        }

        if (Widgets.ButtonImage(copyRect, TexUI.CopyTex))
        {
            selected = ULS_PawnFilters.Duplicate(selected);
            ULS_PawnFilters.NotifyChanged();
        }

        if (HeaderButton(renameRect, TexUI.RenameTex, "ULS_PawnFilter_Header_Rename_Desc", readOnly))
        {
            Find.WindowStack.Add(new Dialog_ULS_RenamePawnFilter(selected, imported => selected = imported));
        }

        if (Widgets.ButtonImage(defaultRect, TexUI.MakeDefault))
        {
            TooltipHandler.ClearTooltipsFrom(defaultRect);
            Find.WindowStack.Add(new FloatMenu(SetDefaultOptions()));
        }
    }

    internal List<FloatMenuOption> SetDefaultOptions()
    {
        ULS_PawnFilter target = selected;
        List<FloatMenuOption> options = new();
        foreach (ULS_PassageGroupKind kind in ULS_PawnFilterMenuIcons.DefaultKinds)
        {
            ULS_PassageGroupKind captured = kind;
            options.Add(new FloatMenuOption(SetDefaultLabelKey(kind).Translate(), () => SetDefault(target, captured),
                ULS_PawnFilterMenuIcons.DefaultMarkOf(kind).icon, Color.white));
        }

        return options;
    }

    private static string SetDefaultLabelKey(ULS_PassageGroupKind kind) => kind switch
    {
        ULS_PassageGroupKind.Door => "ULS_PawnFilter_SetDefault_Door",
        ULS_PassageGroupKind.DetectRaise => "ULS_PawnFilter_SetDefault_DetectRaise",
        ULS_PassageGroupKind.DetectLower => "ULS_PawnFilter_SetDefault_DetectLower",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, ULS_LogText.ThrowText("ULS_Log_Throw_Visual_PawnFilter_KindHasNoDefault"))
    };

    private static bool HeaderButton(Rect rect, Texture2D icon, string tipKey, bool readOnly)
    {
        if (!readOnly)
        {
            TooltipHandler.TipRegion(rect, tipKey.Translate());
            return Widgets.ButtonImage(rect, icon);
        }

        TooltipHandler.TipRegion(rect, "ULS_PawnFilter_Preset_ReadOnly".Translate());
        using (new TextBlock(Color.gray))
        {
            GUI.DrawTexture(rect, icon);
        }

        return false;
    }

    private void SetDefault(ULS_PawnFilter filter, ULS_PassageGroupKind kind)
    {
        ULS_PawnFilter target = ULS_PawnFilters.IsInLibrary(filter.uid) ? filter : ULS_PawnFilters.EnsureEditable(filter);
        if (selected == filter)
        {
            selected = target;
        }

        ULS_PawnFilters.SetDefault(kind, target.uid);
    }

    internal Window DeleteConfirmWindow()
    {
        TaggedString text = "ULS_Dialog_PawnFilter_Delete_Confirm".Translate(selected.Label);
        int users = ULS_PawnFilters.CountUsersInGame(selected.uid);
        bool inTransit = ULS_PawnFilters.IsReferencedInTransit(selected.uid);
        if (inTransit)
        {
            users++;
        }

        if (users > 0)
        {
            text += "\n\n" + (inTransit ? "ULS_Dialog_PawnFilter_DeleteInUseAtLeast" : "ULS_Dialog_PawnFilter_DeleteInUse").Translate(users);
        }

        return new Dialog_MessageBox(text, "DeletePolicyConfirmButton".Translate(), DoDelete, "GoBack".Translate(),
            buttonADestructive: users > 0);
    }

    private void DoDelete()
    {
        AcceptanceReport report = ULS_PawnFilters.TryDelete(selected);
        if (!report.Accepted)
        {
            Messages.Message(report.Reason, MessageTypeDefOf.RejectInput, false);
            return;
        }

        selected = null;
        ULS_PawnFilters.NotifyChanged();
    }

    private void DoEditor(Rect rect)
    {
        string warning = selected.rule.MatchesNothing ? "ULS_PawnFilter_Editor_NoMatchWarning".Translate() : null;
        float sectionHeight;
        using (new TextBlock(GameFont.Medium))
        {
            sectionHeight = Text.LineHeight;
        }

        float contentWidth = ULS_ScrollListing.ContentWidth(rect.width);
        float warningHeight = warning == null ? 0f : Text.CalcHeight(warning, contentWidth) + 4f;
        float footerHeight = sectionHeight + ButtonHeight + warningHeight;
        Rect scrollRect = new(rect.x, rect.y, rect.width, rect.height - footerHeight - Gap);
        Rect footer = new(rect.x, scrollRect.yMax + Gap, contentWidth, footerHeight);

        Listing_Standard listing = editorListing.Begin(scrollRect);

        bool readOnly = selected.IsPreset;
        bool isSaveOnly = !readOnly && !ULS_PawnFilters.IsInLibrary(selected.uid);
        if (readOnly || isSaveOnly)
        {
            using (new TextBlock(Color.gray))
            {
                listing.Label(readOnly
                    ? "ULS_PawnFilter_Preset_ReadOnly".Translate()
                    : "ULS_PawnFilter_SaveOnly_Edit_Desc".Translate());
            }

            listing.Gap(4f);
        }

        DoColorRow(listing.GetRect(ButtonHeight), readOnly);
        listing.Gap();

        ULS_PawnFilterRule rule = selected.rule;
        ULS_FactionBucket factions = rule.factions;
        ULS_PawnTypeBucket types = rule.types;
        ULS_ThreatCondition threat = rule.threat;

        SectionLabel(listing, "Faction");
        foreach ((ULS_FactionBucket bucket, string key, string tipKey, int depth) in FactionRows)
        {
            if (bucket == ULS_FactionBucket.Slave && !ModsConfig.IdeologyActive)
            {
                continue;
            }

            bool on = (factions & bucket) != 0;
            CheckRow(listing, key.Translate().CapitalizeFirst(), tipKey.Translate(), depth, ref on, readOnly);
            factions = on ? factions | bucket : factions & ~bucket;
        }

        listing.Gap();
        SectionLabel(listing, "ULS_PawnFilter_Section_Type");
        foreach ((ULS_PawnTypeBucket bucket, string key, string tipKey) in TypeRows)
        {
            if (bucket == ULS_PawnTypeBucket.EntityOrSubhuman && !ModsConfig.AnomalyActive)
            {
                continue;
            }

            bool on = (types & bucket) != 0;
            CheckRow(listing, key.Translate(), tipKey.Translate(), 0, ref on, readOnly);
            types = on ? types | bucket : types & ~bucket;
        }

        HashSet<string> excludedRaces = new(rule.ExcludedRaces);
        DoOtherRaces(listing, excludedRaces, readOnly);

        editorListing.End();

        using (new TextBlock(GameFont.Medium))
        {
            Widgets.Label(new Rect(footer.x, footer.y, footer.width, sectionHeight),
                "ULS_PawnFilter_Section_Threat".Translate());
        }

        threat = ThreatRadios(new Rect(footer.x, footer.y + sectionHeight, footer.width, ButtonHeight), threat,
            readOnly);

        ULS_PawnFilterRule edited = new(factions, types, threat, excludedRaces);
        if (!edited.Equals(rule))
        {
            ULS_PawnFilter editable = ULS_PawnFilters.EnsureEditable(selected);
            selected = editable;
            editable.rule = edited;
            ULS_PawnFilters.NotifyChanged();
        }

        if (warning != null)
        {
            using (new TextBlock(ColorLibrary.RedReadable))
            {
                Widgets.Label(new Rect(footer.x, footer.yMax - warningHeight + 4f, footer.width, warningHeight - 4f),
                    warning);
            }
        }
    }

    private void DoOtherRaces(Listing_Standard listing, HashSet<string> excludedRaces, bool readOnly)
    {
        List<ThingDef> residual = ULS_PawnFilterRaces.Residual;
        if (residual.Count == 0 || !RaceFoldRow(listing, OtherFoldKey, true, "ULS_PawnFilter_Type_Other".Translate(),
                "ULS_PawnFilter_Type_Other_Desc".Translate(), 0, residual, excludedRaces, readOnly))
        {
            return;
        }

        foreach ((ModContentPack pack, string packLabel, string packTip, List<ThingDef> races) in RaceGroups)
        {
            if (pack != null && !RaceFoldRow(listing, pack.PackageId, pack.IsOfficialMod, packLabel, packTip, 1,
                    races, excludedRaces, readOnly))
            {
                continue;
            }

            foreach (ThingDef race in races)
            {
                bool on = !excludedRaces.Contains(race.defName);
                CheckRow(listing, race.LabelCap, race.description, pack == null ? 1 : 2, ref on, readOnly);
                SetRaceIncluded(excludedRaces, race, on);
            }
        }
    }

    private List<(ModContentPack pack, string label, string tip, List<ThingDef> races)> RaceGroups => raceGroups ??=
        ULS_PawnFilterRaces.Residual
            .GroupBy(race => race.modContentPack is { IsCoreMod: false } pack ? pack : null)
            .OrderBy(group => group.Key == null ? 0 : group.Key.IsOfficialMod ? 1 : 2)
            .ThenBy(group => group.Key?.loadOrder ?? -1)
            .Select(group => (group.Key, group.Key == null ? null : SourceLabel(group.Key),
                group.Key == null ? null : SourceTip(group.Key), group.ToList()))
            .ToList();

    private static string SourceLabel(ModContentPack pack)
    {
        if (!pack.IsOfficialMod)
        {
            return pack.Name;
        }

        ExpansionDef expansion = ModLister.GetExpansionWithIdentifier(pack.PackageId.ToLower());
        return expansion != null ? expansion.LabelCap : pack.Name;
    }

    private static string SourceTip(ModContentPack pack) =>
        WebUtility.HtmlDecode(WebUtility.HtmlDecode(pack.ModMetaData.Description))?.Trim();

    private static void SetRaceIncluded(HashSet<string> excludedRaces, ThingDef race, bool included)
    {
        if (included)
        {
            excludedRaces.Remove(race.defName);
        }
        else
        {
            excludedRaces.Add(race.defName);
        }
    }

    private bool RaceFoldRow(Listing_Standard listing, string foldKey, bool openByDefault, string label, string tip,
        int depth, List<ThingDef> races, HashSet<string> excludedRaces, bool readOnly)
    {
        Rect row = listing.GetRect(Text.LineHeight);
        row.xMin += IndentWidth * depth;
        bool open = openByDefault != foldToggled.Contains(foldKey);
        Rect box = new(row.xMax - 24f, row.y + (row.height - 24f) / 2f, 24f, 24f);

        Rect toggleRect = new(row.x, row.y, box.x - row.x, row.height);
        Widgets.DrawHighlightIfMouseover(toggleRect);
        if (Widgets.ButtonInvisible(toggleRect))
        {
            (open ? SoundDefOf.TabClose : SoundDefOf.TabOpen).PlayOneShotOnCamera();
            if (!foldToggled.Remove(foldKey))
            {
                foldToggled.Add(foldKey);
            }

            open = !open;
        }

        Rect arrow = new(row.x, row.y + (row.height - 18f) / 2f, 18f, 18f);
        GUI.DrawTexture(arrow, open ? TexButton.Collapse : TexButton.Reveal);
        int included = races.Count(race => !excludedRaces.Contains(race.defName));
        Rect labelRect = new(arrow.xMax + 6f, row.y, box.x - arrow.xMax - 6f, row.height);
        string full = "ULS_PawnFilter_Type_RaceGroupLabel".Translate(label, included, races.Count);
        float nameWidth = labelRect.width - (Text.CalcSize(full).x - Text.CalcSize(label).x);
        string name = FitLabel(label, nameWidth);
        using (new TextBlock(TextAnchor.MiddleLeft))
        {
            Widgets.Label(labelRect, "ULS_PawnFilter_Type_RaceGroupLabel".Translate(name, included, races.Count));
        }

        RowTip(row, label, name, tip);

        MultiCheckboxState state = included == 0 ? MultiCheckboxState.Off
            : included == races.Count ? MultiCheckboxState.On : MultiCheckboxState.Partial;
        if (readOnly)
        {
            Widgets.CheckboxDraw(box.x, box.y, state != MultiCheckboxState.Off, disabled: true,
                texChecked: state == MultiCheckboxState.Partial ? Widgets.CheckboxPartialTex : null);
        }
        else
        {
            MultiCheckboxState next = Widgets.CheckboxMulti(box, state);
            if (next != state)
            {
                foreach (ThingDef race in races)
                {
                    SetRaceIncluded(excludedRaces, race, next == MultiCheckboxState.On);
                }
            }
        }

        listing.Gap(listing.verticalSpacing);
        return open;
    }

    private void CheckRow(Listing_Standard listing, string label, string tip, int depth, ref bool on,
        bool readOnly)
    {
        Rect row = listing.GetRect(Text.LineHeight);
        row.xMin += IndentWidth * depth;
        Widgets.DrawHighlightIfMouseover(row);

        string shown = FitLabel(label, row.width - 24f);
        RowTip(row, label, shown, tip);
        Widgets.CheckboxLabeled(row, shown, ref on, readOnly);
        listing.Gap(listing.verticalSpacing);
    }

    private static string FitLabel(string label, float width) =>
        Text.CalcSize(label).x <= width ? label : label.StripTags().Truncate(width);

    private void RowTip(Rect row, string label, string shown, string tip)
    {
        if (!Mouse.IsOver(row))
        {
            return;
        }

        string text = shown == label ? tip : tip.NullOrEmpty() ? label : label + "\n\n" + tip;
        if (!text.NullOrEmpty())
        {
            TooltipHandler.TipRegion(row, ClampTip(text));
        }
    }

    private string ClampTip(string text)
    {
        if (clampedTips.TryGetValue(text, out string clamped))
        {
            return clamped;
        }

        using (new TextBlock(GameFont.Small))
        {
            float maxHeight = Text.LineHeight * TipMaxLines + Text.SpaceBetweenLines * (TipMaxLines - 1);
            clamped = text;
            if (Text.CalcHeight(text, TipWidth) > maxHeight)
            {
                string plain = text.StripTags();
                int fits = 0;
                int tooLong = plain.Length + 1;
                while (tooLong - fits > 1)
                {
                    int middle = (fits + tooLong) / 2;
                    if (Text.CalcHeight(GenText.AddEllipses(plain[..middle].TrimEnd()), TipWidth) <= maxHeight)
                    {
                        fits = middle;
                    }
                    else
                    {
                        tooLong = middle;
                    }
                }

                clamped = GenText.AddEllipses(plain[..fits].TrimEnd());
            }
        }

        clampedTips.Add(text, clamped);
        return clamped;
    }

    private ULS_ThreatCondition ThreatRadios(Rect rect, ULS_ThreatCondition current, bool readOnly)
    {
        const float RadioSize = 24f;
        const float LabelGap = 6f;
        const float ItemGap = 30f;
        ULS_ThreatCondition result = current;

        float total = ThreatRows.Sum(row => Text.CalcSize(row.key.Translate()).x + LabelGap + RadioSize + ItemGap) - ItemGap;
        float maxLabelWidth = total <= rect.width
            ? float.MaxValue
            : (rect.width + ItemGap) / ThreatRows.Length - ItemGap - LabelGap - RadioSize;
        float x = rect.x;
        foreach ((ULS_ThreatCondition condition, string key, string tipKey) in ThreatRows)
        {
            string full = key.Translate();
            string label = FitLabel(full, maxLabelWidth);
            Rect item = new(x, rect.y, Text.CalcSize(label).x + LabelGap + RadioSize, rect.height);
            if (Mouse.IsOver(item))
            {
                Widgets.DrawHighlight(item);
            }

            RowTip(item, full, label, tipKey.Translate());
            if (Widgets.RadioButtonLabeled(item, label, condition == current, readOnly) && !readOnly)
            {
                result = condition;
            }

            x = item.xMax + ItemGap;
        }

        return result;
    }

    private static void SectionLabel(Listing_Standard listing, string key)
    {
        using (new TextBlock(GameFont.Medium))
        {
            listing.Label(key.Translate());
        }
    }

    private void DoColorRow(Rect rect, bool readOnly)
    {
        Rect swatch = new(rect.x, rect.y + (rect.height - IconSize) / 2f, IconSize, IconSize);
        Widgets.DrawBoxSolid(swatch, selected.color);
        Rect button = new(swatch.xMax + Gap, rect.y, 120f, rect.height);
        if (readOnly)
        {
            TooltipHandler.TipRegion(button, "ULS_PawnFilter_Preset_ReadOnly".Translate());
            using (new TextBlock(Color.gray))
            {
                Widgets.ButtonText(button, "ULS_PawnFilter_Editor_Color".Translate(), active: false);
            }

            return;
        }

        if (Widgets.ButtonText(button, "ULS_PawnFilter_Editor_Color".Translate()))
        {
            Find.WindowStack.Add(ColorPickerWindow());
        }
    }

    internal Window ColorPickerWindow() => new Dialog_ULS_PawnFilterColorPicker(selected);
}
