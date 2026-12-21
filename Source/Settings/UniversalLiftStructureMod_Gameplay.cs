namespace Universal_Lift_Structure;

public partial class UniversalLiftStructureMod
{
    private void DrawControllerGroup(Listing_Standard listing)
    {
        DrawSectionTitle(listing, "ULS_Settings_Controller_ControlMode".Translate());
        DrawControlModeRadio(listing, ULS_LiftControlMode.Remote, "ULS_Settings_Controller_ControlMode_Remote");
        DrawControlModeRadio(listing, ULS_LiftControlMode.Operator, "ULS_Settings_Controller_ControlMode_Operator");

        DrawSectionTitle(listing, "ULS_Settings_Controller_Section_LiftParameters".Translate());
        listing.Gap(4f);
        float scaleMin = UniversalLiftStructureSettings.LiftDurationScaleMin;
        float scaleMax = UniversalLiftStructureSettings.LiftDurationScaleMax;
        Rect liftScaleRow = IndentedRow(listing);
        float scaleBefore = Settings.liftDurationScale;
        string scaleLabel = "ULS_Settings_Controller_LiftDurationScale".Translate(scaleBefore.ToStringByStyle(ToStringStyle.FloatMaxTwo, ToStringNumberSense.Factor));
        float scaleAfter = Widgets.HorizontalSlider(liftScaleRow, scaleBefore, scaleMin, scaleMax, false,
            scaleLabel, scaleMin.ToString("0.0"), scaleMax.ToString("0"), 0.01f);
        if (Math.Abs(scaleAfter - scaleBefore) > 0.0001f)
        {
            Settings.liftDurationScale = scaleAfter;
        }

        listing.Gap(6f);
        DrawPassThroughSlider(listing);
        listing.Gap(6f);
        DrawCheckIntervalSlider(listing);
        DrawTraySliders(listing);
        listing.Gap(6f);
        DrawIndentedCheckbox(listing, "ULS_Settings_Controller_WellBlocksShots",
            ref Settings.wellBlocksShots, "ULS_Settings_Controller_WellBlocksShots_Desc");
        ULS_CompatSettings.DrawSlot(ULS_CompatSettingsSlot.WellBlocksShots, listing);
        DrawIndentedCheckbox(listing, "ULS_Settings_Controller_LiftsInterruptEnemyPathing",
            ref Settings.liftsInterruptEnemyPathing, "ULS_Settings_Controller_LiftsInterruptEnemyPathing_Desc");

        DrawSectionTitle(listing, "ULS_Settings_Controller_Section_ConfirmDialog".Translate());
        DrawIndentedCheckbox(listing, "ULS_Settings_Controller_ConfirmLowerRoofCollapse",
            ref Settings.confirmLowerRoofCollapse, "ULS_Settings_Controller_ConfirmLowerRoofCollapse_Desc");

        DrawSectionTitle(listing, "ULS_Settings_Controller_Section_Damage".Translate());
        DrawIndentedCheckbox(listing, "ULS_Settings_Controller_DamageImmune",
            ref Settings.liftControllerDamageImmune);

        Rect consoleSubRect = IndentedRow(listing);
        consoleSubRect.xMin += SectionIndent;
        bool consoleDisabled = !Settings.liftControllerDamageImmune;
        if (consoleDisabled)
        {
            GUI.color = Color.gray;
        }

        Widgets.CheckboxLabeled(consoleSubRect,
            "ULS_Settings_Controller_ConsoleDamageImmune".Translate(),
            ref Settings.enemiesIgnoreLiftConsole,
            disabled: consoleDisabled);
        GUI.color = Color.white;
    }

    private static void DrawControlModeRadio(Listing_Standard listing, ULS_LiftControlMode mode, string key)
    {
        if (listing.RadioButton(key.Translate(), Settings.liftControlMode == mode, SectionIndent,
                (key + "_Desc").Translate()))
        {
            Settings.liftControlMode = mode;
        }
    }

    private static void DrawPassThroughSlider(Listing_Standard listing)
    {
        int heightMin = 100 - UniversalLiftStructureSettings.AutoGroupPassThroughPercentMax;
        int heightMax = 100 - UniversalLiftStructureSettings.AutoGroupPassThroughPercentMin;
        int heightBefore = 100 - Settings.liftPassThroughPercent;
        string passLabel = "ULS_Settings_Controller_PassThroughHeight".Translate(heightBefore);
        Rect passRow = IndentedRow(listing);
        int heightAfter = (int)MathF.Round(Widgets.HorizontalSlider(passRow, heightBefore,
            heightMin, heightMax, false, passLabel, heightMin.ToString(), heightMax.ToString(), 1f));
        if (heightAfter != heightBefore)
        {
            Settings.liftPassThroughPercent = 100 - heightAfter;
        }

        TooltipHandler.TipRegion(passRow, "ULS_Settings_Controller_PassThroughHeight_Desc".Translate());
    }

    private static void DrawTraySliders(Listing_Standard listing)
    {
        listing.Gap(6f);
        Rect row = IndentedRow(listing);
        int percent = (int)MathF.Round(Settings.trayLiftSlowdownPerTray * 100f);
        string label = "ULS_Settings_Controller_TrayLiftDuration".Translate((percent / 100f).ToStringPercent());
        int nextPercent = (int)MathF.Round(Widgets.HorizontalSlider(row, percent,
            UniversalLiftStructureSettings.TrayLiftSlowdownPerTrayMin * 100f,
            UniversalLiftStructureSettings.TrayLiftSlowdownPerTrayMax * 100f, false, label, roundTo: 1f));
        if (nextPercent != percent) Settings.trayLiftSlowdownPerTray = nextPercent / 100f;
        TooltipHandler.TipRegion(row, "ULS_Settings_Controller_TrayLiftDuration_Desc".Translate());

        listing.Gap(6f);
        row = IndentedRow(listing);
        int ticks = (int)MathF.Round(Settings.traySwitchTicksPerTray / 6f) * 6;
        label = "ULS_Settings_Controller_TraySwitchDuration".Translate((ticks / 60f).ToString("F1"));
        int nextTicks = (int)MathF.Round(Widgets.HorizontalSlider(row, ticks,
            UniversalLiftStructureSettings.TraySwitchTicksPerTrayMin,
            UniversalLiftStructureSettings.TraySwitchTicksPerTrayMax, false, label, roundTo: 6f));
        if (nextTicks != ticks) Settings.traySwitchTicksPerTray = nextTicks;
        TooltipHandler.TipRegion(row, "ULS_Settings_Controller_TraySwitchDuration_Desc".Translate());
    }

    private static void DrawCheckIntervalSlider(Listing_Standard listing)
    {
        int intervalMin = UniversalLiftStructureSettings.AutoGroupCheckIntervalTicksMin;
        int intervalMax = UniversalLiftStructureSettings.AutoGroupCheckIntervalTicksMax;
        int intervalBefore = Settings.detectCheckIntervalTicks;
        string intervalLabel = "ULS_Settings_Controller_AutoGroupCheckInterval".Translate(intervalBefore);
        Rect intervalRow = IndentedRow(listing);
        int intervalAfter = (int)MathF.Round(Widgets.HorizontalSlider(intervalRow, intervalBefore,
            intervalMin, intervalMax, false, intervalLabel, intervalMin.ToString(), intervalMax.ToString(), 1f));
        if (intervalAfter != intervalBefore)
        {
            Settings.detectCheckIntervalTicks = intervalAfter;
        }

        TooltipHandler.TipRegion(intervalRow, "ULS_Settings_Controller_AutoGroupCheckInterval_Desc".Translate());
    }

    private void DrawStorageGroup(Listing_Standard listing)
    {
        DrawSectionTitle(listing, "ULS_Settings_Lowering_Section_Scope".Translate());
        DrawLoweringHeader(LoweringTableRow(listing));
        int row = 0;
        DrawLoweringRow(LoweringTableRow(listing), row++, "ULS_Settings_Lowering_Category_MainBuilding",
            ref Settings.lowerStructures, ref Settings.liftButtonOnStructures);
        DrawLoweringRow(LoweringTableRow(listing), row++, "ULS_Settings_Lowering_Category_AuxiliaryBuilding",
            ref Settings.lowerNonEdifice, ref Settings.liftButtonOnNonEdifice);
        DrawLoweringRow(LoweringTableRow(listing), row++, "ULS_Settings_Lowering_Category_CableAndPipe",
            ref Settings.lowerConduitLayer, ref Settings.liftButtonOnConduitLayer);
        DrawLoweringRow(LoweringTableRow(listing), row++, "ULS_Settings_Lowering_Category_Creature",
            ref Settings.lowerPawns, ref Settings.liftButtonOnPawns);
        DrawLoweringRow(LoweringTableRow(listing), row++, "ULS_Settings_Lowering_Category_Corpse",
            ref Settings.lowerCorpses, ref Settings.liftButtonOnCorpses);
        DrawLoweringRow(LoweringTableRow(listing), row++, "ULS_Settings_Lowering_Category_Item",
            ref Settings.lowerItems, ref Settings.liftButtonOnItems);
        DrawLoweringRow(LoweringTableRow(listing), row++, "ULS_Settings_Lowering_Category_Plant",
            ref Settings.lowerPlants, ref Settings.liftButtonOnPlants);
        DrawLowerOtherRow(LoweringTableRow(listing), row);

        DrawSectionTitle(listing, "ULS_Settings_Lowering_Section_Lowerability".Translate());
        DrawIndentedCheckbox(listing, "ULS_Settings_Lowering_AllowLowerNonDestroyable",
            ref Settings.allowLowerNonDestroyable, "ULS_Settings_Lowering_AllowLowerNonDestroyable_Desc");
        DrawIndentedCheckbox(listing, "ULS_Settings_Lowering_RequireWaterSupport",
            ref Settings.requireWaterDeckSupport, "ULS_Settings_Lowering_RequireWaterSupport_Desc");
        DrawIndentedCheckbox(listing, "ULS_Settings_Lowering_RequireNoOverhang",
            ref Settings.requireOverhangSupport, "ULS_Settings_Lowering_RequireNoOverhang_Desc");
        ULS_CompatSettings.DrawSlot(ULS_CompatSettingsSlot.OverhangSupport, listing);

        DrawSectionTitle(listing, "ULS_Settings_Lowering_Section_LoweredTargets".Translate());
        DrawIndentedCheckbox(listing, "ULS_Settings_Lowering_KeepLoweredActive", ref Settings.tickLoweredContents,
            "ULS_Settings_Lowering_KeepLoweredActive_Desc");
    }

    private const int LoweringTableColumns = 2;
    private const float LoweringTableNameWidthFraction = 0.5f;

    private const float LoweringTableRowHeight = 24f;

    private static Rect LoweringTableRow(Listing_Standard listing)
    {
        Rect rect = listing.GetRect(LoweringTableRowHeight);
        rect.xMin += SectionIndent;
        return rect;
    }

    private static Rect LowerInCell(Rect row, int column) =>
        TableCell(row, column, LoweringTableColumns, LoweringTableNameWidthFraction);

    private static void DrawLoweringHeader(Rect row)
    {
        DrawTableHeaderCell(LowerInCell(row, 0), "ULS_Settings_Lowering_Column_Lowerable");
        DrawTableHeaderCell(LowerInCell(row, 1), "ULS_Settings_Lowering_Column_LiftButton");
    }

    private static void DrawLoweringRow(Rect row, int index, string key, ref bool store, ref bool liftButton)
    {
        DrawTableRowName(row, LowerInCell(row, -1), index, key);
        DrawTableCheckbox(LowerInCell(row, 0), ref store);
        Rect buttonCell = LowerInCell(row, 1);
        if (store)
        {
            DrawTableCheckbox(buttonCell, ref liftButton);
            return;
        }

        bool shownOff = false;
        DrawTableCheckbox(buttonCell, ref shownOff, disabled: true);
        TooltipHandler.TipRegion(buttonCell, "ULS_Settings_Lowering_Column_LiftButtonDisabled_Desc".Translate());
    }

    private static void DrawLowerOtherRow(Rect row, int index)
    {
        DrawTableRowName(row, LowerInCell(row, -1), index, "ULS_Settings_Lowering_Category_Misc");
        DrawTableCheckbox(LowerInCell(row, 0), ref Settings.lowerOther);
    }
}
