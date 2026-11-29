namespace Universal_Lift_Structure;

public partial class UniversalLiftStructureMod
{
    private const float OverlayNameWidthFraction = 0.34f;

    private static readonly ULS_OverlayWhen[] OverlayColumns =
        { ULS_OverlayWhen.Overview, ULS_OverlayWhen.Selected, ULS_OverlayWhen.Placing };

    private sealed class OverlayRow
    {
        public string key;
        public ULS_OverlayWhen columns;
        public Func<UniversalLiftStructureSettings, ULS_OverlayWhen> get;
        public Action<UniversalLiftStructureSettings, ULS_OverlayWhen> set;
    }

    private const ULS_OverlayWhen AllOverlayColumns =
        ULS_OverlayWhen.Overview | ULS_OverlayWhen.Selected | ULS_OverlayWhen.Placing;

    private static OverlayRow FlagsRow(string key, Func<UniversalLiftStructureSettings, ULS_OverlayWhen> get,
        Action<UniversalLiftStructureSettings, ULS_OverlayWhen> set, ULS_OverlayWhen columns = AllOverlayColumns) =>
        new() { key = key, columns = columns, get = get, set = set };

    private static OverlayRow SwitchRow(string key, ULS_OverlayWhen column,
        Func<UniversalLiftStructureSettings, bool> get, Action<UniversalLiftStructureSettings, bool> set) =>
        new()
        {
            key = key, columns = column,
            get = s => get(s) ? column : 0,
            set = (s, v) => set(s, (v & column) != 0)
        };

    private static readonly OverlayRow GroupLabelRow = new() { key = "ULS_Settings_Overlay_GroupLabel" };

    private static readonly (string key, OverlayRow[] rows)[] OverlayGroups =
    {
        ("ULS_Settings_Overlay_Group_Identity", new[]
        {
            GroupLabelRow,
            FlagsRow("ULS_Settings_Overlay_ControllerMarker", s => s.overlayCellMark, (s, v) => s.overlayCellMark = v,
                ULS_OverlayWhen.Overview | ULS_OverlayWhen.Placing),
            SwitchRow("ULS_Settings_Overlay_GroupOutline", ULS_OverlayWhen.Selected, s => s.overlayGroupOutline,
                (s, v) => s.overlayGroupOutline = v),
            SwitchRow("ULS_Settings_Overlay_MergePreview", ULS_OverlayWhen.Placing, s => s.overlayMergePreview,
                (s, v) => s.overlayMergePreview = v),
            FlagsRow("ULS_Settings_Overlay_LoweredGhosts", s => s.overlayGhosts, (s, v) => s.overlayGhosts = v)
        }),
        ("ULS_Settings_Overlay_Group_Range", new[]
        {
            FlagsRow("ULS_Settings_Overlay_DetectRange", s => s.overlayScanRange, (s, v) => s.overlayScanRange = v),
            SwitchRow("ULS_Settings_Overlay_DetectRangePreview", ULS_OverlayWhen.Placing, s => s.overlayScanRangePreview,
                (s, v) => s.overlayScanRangePreview = v),
            FlagsRow("ULS_Settings_Overlay_LinkedRange", s => s.overlayLinkedRange, (s, v) => s.overlayLinkedRange = v)
        }),
        ("ULS_Settings_Overlay_Group_Warning", new[]
        {
            FlagsRow("ULS_Settings_Overlay_ProblemCells", s => s.overlayProblemCells, (s, v) => s.overlayProblemCells = v),
            SwitchRow("ULS_Settings_Overlay_RaiseBlockedPreview", ULS_OverlayWhen.Selected, s => s.overlayRaiseHoldPreview,
                (s, v) => s.overlayRaiseHoldPreview = v),
            FlagsRow("ULS_Settings_Overlay_OverhangWarning", s => s.overlayOverhangStripes, (s, v) => s.overlayOverhangStripes = v),
            SwitchRow("ULS_Settings_Overlay_SupportWarning", ULS_OverlayWhen.Placing, s => s.overlayCarryPreview,
                (s, v) => s.overlayCarryPreview = v)
        }),
        ("ULS_Settings_Overlay_Group_Power", new[]
        {
            FlagsRow("ULS_Settings_Overlay_PowerRange", s => s.overlayPowerRange, (s, v) => s.overlayPowerRange = v),
            SwitchRow("ULS_Settings_Overlay_PowerLink", ULS_OverlayWhen.Placing, s => s.overlayPowerLink,
                (s, v) => s.overlayPowerLink = v)
        })
    };

    private static int collapsedOverlayGroupMask;

    private void DrawOverlayGroup(Listing_Standard listing)
    {
        Rect header = listing.GetRect(TableRowHeight);
        DrawOverlayHeader(header);

        int rowIndex = 0;
        for (int g = 0; g < OverlayGroups.Length; g++)
        {
            (string key, OverlayRow[] rows) = OverlayGroups[g];
            DrawOverlayGroupHeader(listing.GetRect(TableRowHeight), g, key);
            if ((collapsedOverlayGroupMask & (1 << g)) != 0)
            {
                continue;
            }

            foreach (OverlayRow row in rows)
            {
                Rect rect = listing.GetRect(TableRowHeight);
                if (row == GroupLabelRow)
                {
                    DrawOverlayLabelRow(rect, rowIndex++);
                }
                else
                {
                    DrawOverlayFlagsRow(rect, rowIndex++, row);
                }
            }
        }
    }

    private static void DrawOverlayGroupHeader(Rect row, int groupIndex, string key)
    {
        Widgets.DrawHighlight(row);
        Rect name = OverlayCell(row, -1);
        bool collapsed = (collapsedOverlayGroupMask & (1 << groupIndex)) != 0;
        GUI.DrawTexture(new Rect(name.x + 4f, name.y + (name.height - 18f) / 2f, 18f, 18f),
            collapsed ? TexButton.Reveal : TexButton.Collapse);
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(name.x + 26f, name.y, name.width - 26f, name.height), key.Translate());
        Text.Anchor = TextAnchor.UpperLeft;
        Widgets.DrawHighlightIfMouseover(name);
        if (Widgets.ButtonInvisible(name))
        {
            collapsedOverlayGroupMask ^= 1 << groupIndex;
        }
    }

    private static Rect OverlayCell(Rect row, int column) =>
        TableCell(row, column, OverlayColumns.Length, OverlayNameWidthFraction);

    private static void DrawOverlayHeader(Rect row)
    {
        for (int c = 0; c < OverlayColumns.Length; c++)
        {
            DrawTableHeaderCell(OverlayCell(row, c), "ULS_Settings_Overlay_Column_" + OverlayColumns[c]);
        }
    }

    private static void DrawOverlayRowName(Rect row, int index, string key)
    {
        DrawTableRowName(row, OverlayCell(row, -1), index, key);
    }

    private static void DrawOverlayFlagsRow(Rect rect, int index, OverlayRow row)
    {
        DrawOverlayRowName(rect, index, row.key);
        UniversalLiftStructureSettings settings = Settings;
        ULS_OverlayWhen flags = row.get(settings);
        for (int c = 0; c < OverlayColumns.Length; c++)
        {
            ULS_OverlayWhen bit = OverlayColumns[c];
            if ((row.columns & bit) == 0)
            {
                continue;
            }

            bool on = (flags & bit) != 0;
            DrawTableCheckbox(OverlayCell(rect, c), ref on);
            flags = on ? flags | bit : flags & ~bit;
        }

        row.set(settings, flags);
    }

    private static void DrawOverlayLabelRow(Rect row, int index)
    {
        DrawOverlayRowName(row, index, "ULS_Settings_Overlay_GroupLabel");
        DrawLabelStyleButton(OverlayCell(row, 0), Settings.overlayLabelOverview, v => Settings.overlayLabelOverview = v);
        DrawLabelStyleButton(OverlayCell(row, 1), Settings.overlayLabelSelected, v => Settings.overlayLabelSelected = v);
        DrawLabelStyleButton(OverlayCell(row, 2), Settings.overlayLabelPlacing, v => Settings.overlayLabelPlacing = v);
    }

    private static void DrawLabelStyleButton(Rect cell, ULS_GroupLabelStyle current, Action<ULS_GroupLabelStyle> set)
    {
        Rect button = cell.ContractedBy(3f);
        if (Widgets.ButtonText(button, ("ULS_Settings_Overlay_GroupLabelStyle_" + current).Translate()))
        {
            List<FloatMenuOption> options = new();
            foreach (ULS_GroupLabelStyle style in Enum.GetValues(typeof(ULS_GroupLabelStyle)))
            {
                ULS_GroupLabelStyle captured = style;
                options.Add(new FloatMenuOption(("ULS_Settings_Overlay_GroupLabelStyle_" + style).Translate(),
                    () => ULS_SettingsEffects.Mutate(s => set(captured))));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }
    }
}
