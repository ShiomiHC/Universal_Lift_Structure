using Verse.Sound;

namespace Universal_Lift_Structure;

public partial class UniversalLiftStructureMod : Mod
{
    private const string HarmonyId = "shiomi.UniversalLiftStructure";

    public static UniversalLiftStructureSettings Settings;

    private ULS_SettingsGroup currentGroup = ULS_SettingsGroup.Controller;
    private readonly ULS_ScrollListing groupListing = new();
    private ULS_SettingsTab currentTab = ULS_SettingsTab.Settings;
    private readonly List<TabRecord> tabs = new();
    private ULS_PawnFilterManagerPanel pawnFilterPanel;
    private readonly ULS_TwoStepButton settingsResetButton = new();

    private const float NavWidth = 170f;
    private const float ResetButtonHeight = 30f;

    public UniversalLiftStructureMod(ModContentPack content) : base(content)
    {
        Settings = GetSettings<UniversalLiftStructureSettings>();

        LongEventHandler.ExecuteWhenFinished(() =>
        {
            ULS_RenderDirty.Check(ULS_RenderDirty.CoreFlags);
            ULS_DefAdjuster.CheckTrayExpansion();
            ULS_DefAdjuster.InjectWaterOrBridgeableAffordance();
            ULS_DefAdjuster.ApplyImmunity(
                Settings.liftControllerDamageImmune,
                Settings.enemiesIgnoreLiftConsole);
        });

        Harmony harmony = new(HarmonyId);
        harmony.PatchAll(typeof(UniversalLiftStructureMod).Assembly);
    }

    public override string SettingsCategory()
    {
        return "ULS_Settings_Tab_Category".Translate();
    }

    public override void WriteSettings()
    {
        base.WriteSettings();
        ULS_CompatSettings.Write();
    }

    public override void DoSettingsWindowContents(Rect inRect)
    {
        ULS_SettingsEffects.Snapshot before = ULS_SettingsEffects.Snapshot.Capture(Settings);

        Rect body = new(inRect.x, inRect.y + TabDrawer.TabHeight, inRect.width, inRect.height - TabDrawer.TabHeight);
        tabs.Clear();
        tabs.Add(new TabRecord("ULS_Settings_Tab_Settings".Translate(), () => currentTab = ULS_SettingsTab.Settings,
            currentTab == ULS_SettingsTab.Settings));
        tabs.Add(new TabRecord("ULS_Settings_Tab_PawnFilters".Translate(), () => currentTab = ULS_SettingsTab.PawnFilters,
            currentTab == ULS_SettingsTab.PawnFilters));
        Widgets.DrawMenuSection(body);
        TabDrawer.DrawTabs(body, tabs);
        Rect content = body.ContractedBy(10f);
        if (currentTab == ULS_SettingsTab.Settings)
        {
            DrawSettingsTab(content);
        }
        else
        {
            DrawPawnFiltersTab(content);
        }

        ULS_SettingsEffects.Apply(in before, Settings);
    }

    private void DrawSettingsTab(Rect rect)
    {
        const float gap = 10f;
        Rect navRect = new(rect.x, rect.y, NavWidth, rect.height);
        Rect contentRect = new(rect.x + NavWidth + gap, rect.y, rect.width - NavWidth - gap, rect.height);

        DrawNav(navRect);
        if (currentGroup == ULS_SettingsGroup.Compat && !ULS_CompatSettings.Any)
        {
            currentGroup = ULS_SettingsGroup.Controller;
        }

        Listing_Standard header = new();
        header.Begin(contentRect);
        using (new TextBlock(GameFont.Medium))
        {
            header.Label(GroupLabelKey(currentGroup).Translate());
        }

        GUI.color = Color.gray;
        header.Label((GroupLabelKey(currentGroup) + "_Subtitle").Translate());
        GUI.color = Color.white;
        header.GapLine();
        contentRect.yMin += header.CurHeight;
        header.End();

        Listing_Standard listing = groupListing.Begin(contentRect);
        switch (currentGroup)
        {
            case ULS_SettingsGroup.Controller: DrawControllerGroup(listing); break;
            case ULS_SettingsGroup.Lowering: DrawStorageGroup(listing); break;
            case ULS_SettingsGroup.Presentation: DrawPresentationGroup(listing); break;
            case ULS_SettingsGroup.Overlay: DrawOverlayGroup(listing); break;
            case ULS_SettingsGroup.Compat: ULS_CompatSettings.DrawCompatGroup(listing); break;
            case ULS_SettingsGroup.Debug: DrawDebugGroup(listing); break;
            default: throw new ArgumentOutOfRangeException();
        }

        groupListing.End();
    }

    private void DrawPawnFiltersTab(Rect rect)
    {
        pawnFilterPanel ??= new ULS_PawnFilterManagerPanel(null);
        Rect resetRect = ResetButtonRect(rect);
        pawnFilterPanel.Draw(new Rect(rect.x, rect.y, rect.width, resetRect.y - 8f - rect.y));
        pawnFilterPanel.DrawResetButton(resetRect);
    }

    private static Rect ResetButtonRect(Rect tabRect) =>
        new(tabRect.x, tabRect.yMax - ResetButtonHeight - 2f, NavWidth, ResetButtonHeight);

    private static string GroupLabelKey(ULS_SettingsGroup group) => "ULS_Settings_Tab_" + group;

    private void DrawNav(Rect rect)
    {
        Listing_Standard nav = new();
        nav.Begin(rect);
        DrawNavHeader(nav, "ULS_Settings_Tab_Category_Mechanics");
        DrawNavButton(nav, ULS_SettingsGroup.Controller);
        DrawNavButton(nav, ULS_SettingsGroup.Lowering);
        DrawNavHeader(nav, "ULS_Settings_Tab_Category_Presentation");
        DrawNavButton(nav, ULS_SettingsGroup.Presentation);
        DrawNavButton(nav, ULS_SettingsGroup.Overlay);
        DrawNavHeader(nav, "ULS_Settings_Tab_Category_Other");
        if (ULS_CompatSettings.Any)
        {
            DrawNavButton(nav, ULS_SettingsGroup.Compat);
        }

        DrawNavButton(nav, ULS_SettingsGroup.Debug);
        nav.End();

        if (settingsResetButton.Draw(ResetButtonRect(rect), "ULS_Settings_Tab_ResetToDefault".Translate(),
                "ULS_Settings_Tab_ResetToDefault_Confirm".Translate(), "ULS_Settings_Tab_ResetToDefault_Desc".Translate()))
        {
            ResetSettings();
        }
    }

    internal void ResetSettings()
    {
        Settings.ResetToDefault();
        ULS_CompatSettings.ResetToDefault();
        WriteSettings();
    }

    private static void DrawNavHeader(Listing_Standard nav, string key)
    {
        nav.Gap(6f);
        Text.Font = GameFont.Tiny;
        GUI.color = Color.gray;
        nav.Label(key.Translate());
        GUI.color = Color.white;
        Text.Font = GameFont.Small;
    }

    private void DrawNavButton(Listing_Standard nav, ULS_SettingsGroup group)
    {
        Rect rect = nav.GetRect(28f);
        if (currentGroup == group)
        {
            Widgets.DrawHighlightSelected(rect);
        }
        else if (Mouse.IsOver(rect))
        {
            Widgets.DrawHighlight(rect);
        }

        MouseoverSounds.DoRegion(rect, SoundDefOf.Mouseover_Tab);
        if (Widgets.ButtonInvisible(rect, doMouseoverSound: false) && currentGroup != group)
        {
            SoundDefOf.RowTabSelect.PlayOneShotOnCamera();
            currentGroup = group;
            groupListing.ResetScroll();
        }

        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(rect.x + 12f, rect.y, rect.width - 12f, rect.height), GroupLabelKey(group).Translate());
        Text.Anchor = TextAnchor.UpperLeft;
        nav.Gap(2f);
    }
}
