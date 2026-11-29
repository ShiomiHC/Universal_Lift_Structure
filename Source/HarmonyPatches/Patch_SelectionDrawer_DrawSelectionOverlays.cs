namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(SelectionDrawer), nameof(SelectionDrawer.DrawSelectionOverlays))]
public static class Patch_SelectionDrawer_DrawSelectionOverlays
{
    public static void Postfix()
    {
        if (Current.ProgramState is not ProgramState.Playing)
        {
            return;
        }

        if (Find.ScreenshotModeHandler.Active)
        {
            return;
        }

        Map map = Find.CurrentMap;
        if (map is null || map.Disposed)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        ULS_AutoGroupMapComponent autoGroupComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        ULS_OverlayWhen all = ULS_OverlayLayers.ActiveAllGroups();

        ULS_OverlayLayers.CollectSelectedGroupIds(map, TmpSelectedGroupIds);
        if (all != ULS_OverlayWhen.None)
        {
            groupComp.GetAllGroupIds(TmpGroupIds);
        }
        else
        {
            TmpGroupIds.AddRange(TmpSelectedGroupIds);
        }

        bool allGhosts = ULS_OverlayLayers.AllGroupGhosts(all);
        foreach (int groupId in TmpGroupIds)
        {
            DrawGroup(map, groupComp, autoGroupComp, settings, groupId, all,
                TmpSelectedGroupIds.Contains(groupId), allGhosts);
        }

        TmpGroupIds.Clear();
        TmpSelectedGroupIds.Clear();

        if (allGhosts && !ULS_LiftPresenter.IsDefaultView(map) &&
            ULS_DrawCompatHooks.LoweredGhostsLayered?.Invoke(map) != true)
        {
            DrawAllGhosts(map, groupComp);
        }

        if ((all & ULS_OverlayWhen.Placing) != 0 && settings.overlayCarryPreview)
        {
            DrawPlacementCarryPreview(map, groupComp);
        }

        ULS_LinkedRangeOverlay.Draw(map, (settings.overlayLinkedRange & all & ULS_OverlayWhen.Overview) != 0,
            (settings.overlayLinkedRange & ULS_OverlayWhen.Selected) != 0,
            (settings.overlayLinkedRange & ULS_OverlayWhen.Placing) != 0 && ULS_OverlayLayers.IsLinkedRangeHover());

        ULS_PowerRangeOverlay.Draw(map, (settings.overlayPowerRange & all & ULS_OverlayWhen.Overview) != 0,
            (settings.overlayPowerRange & ULS_OverlayWhen.Selected) != 0);
    }

    [ULS_ScratchBuffer]
    private static readonly List<int> TmpGroupIds = new();

    private static void DrawAllGhosts(Map map, ULS_ControllerGroupMapComponent groupComp)
    {
        ULS_LoweredGhostIndex index = groupComp.loweredGhostIndex;
        index.Refresh(groupComp);
        CellRect view = Find.CameraDriver.CurrentViewRect.ExpandedBy(1);
        List<Building_LiftController> controllers = index.controllers;
        for (int i = 0; i < controllers.Count; i++)
        {
            Building_LiftController controller = controllers[i];
            if (controller.Spawned && controller.Map == map && view.Contains(controller.Position) &&
                !controller.Position.Fogged(map))
            {
                controller.DrawLoweredGhost();
            }
        }
    }

    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> TmpPlacementBlockCells = new();

    private static void DrawPlacementCarryPreview(Map map, ULS_ControllerGroupMapComponent groupComp)
    {
        ULS_PlacementCarryPreview.CollectCarryWarningCells(map, groupComp, TmpPlacementBlockCells);
        ULS_OverlayDraw.DrawPlacementGlow(TmpPlacementBlockCells);
        TmpPlacementBlockCells.Clear();
    }

    [ULS_ScratchBuffer]
    private static readonly List<int> TmpSelectedGroupIds = new();
    [ULS_ScratchBuffer]
    private static readonly HashSet<IntVec3> TmpLandingConflictSet = new();
    [ULS_ScratchBuffer]
    private static readonly List<(IntVec3 cell, ULS_LiftBlockKind kind, ULS_LiftActionRequest direction)>
        TmpAnomalyCells = new();

    private static void DrawGroup(Map map, ULS_ControllerGroupMapComponent groupComp,
        ULS_AutoGroupMapComponent autoComp, UniversalLiftStructureSettings settings, int groupId,
        ULS_OverlayWhen all, bool selected, bool allGhosts)
    {
        if (!groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> occupiedCells) ||
            occupiedCells.Count == 0)
        {
            return;
        }

        if (selected && settings.overlayGroupOutline)
        {
            DrawGroupOutline(autoComp, groupId, occupiedCells, ULS_OverlayDraw.SelectedOutlineAlpha);
        }

        bool problemCells = ULS_OverlayLayers.Shows(settings.overlayProblemCells, all, selected);
        bool stripes = ULS_OverlayLayers.Shows(settings.overlayOverhangStripes, all, selected);
        bool raiseHoldPreview = selected && settings.overlayRaiseHoldPreview;
        if (problemCells || stripes || raiseHoldPreview)
        {
            DrawGroupProblemCells(map, groupComp, groupId, occupiedCells, problemCells, stripes, raiseHoldPreview,
                landingFast: selected);
        }

        if (ULS_OverlayLayers.Shows(settings.overlayScanRange, all, selected))
        {
            DrawGroupScanRange(autoComp, groupId);
        }

        if (!allGhosts && selected && (settings.overlayGhosts & ULS_OverlayWhen.Selected) != 0)
        {
            DrawGroupGhosts(map, occupiedCells);
        }
    }

    private static void DrawGroupOutline(ULS_AutoGroupMapComponent autoComp, int groupId, ULS_ReadOnlyListView<IntVec3> cells,
        float alpha)
    {
        ULS_OverlayDraw.DrawGroupOutline(cells, ULS_OverlayLayers.GroupColor(autoComp, groupId, alpha));
    }

    private static void DrawGroupProblemCells(Map map, ULS_ControllerGroupMapComponent groupComp, int groupId,
        ULS_ReadOnlyListView<IntVec3> groupCells, bool drawCells, bool drawFlashes,
        bool raiseHoldPreview, bool landingFast)
    {
        Building_LiftController controller = null;
        foreach (IntVec3 cell in groupCells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out controller))
            {
                break;
            }
        }

        if (controller == null)
        {
            return;
        }

        if (!controller.IsGizmoCacheValid)
        {
            controller.RefreshGizmoCache();
        }

        ULS_ProblemCellCache cache = groupComp.ProblemCellCacheFor(groupId);
        if (RefreshVerdictCells(cache, controller))
        {
            cache.landingGate.Expire();
        }

        CellRect view = Find.CameraDriver.CurrentViewRect.ExpandedBy(1);
        if (!view.Overlaps(GroupCellBounds(groupCells)) &&
            (cache.anomalyExtent.IsEmpty || !view.Overlaps(cache.anomalyExtent)))
        {
            return;
        }

        if ((raiseHoldPreview || drawCells && groupComp.IsGroupRaiseHeld(groupId)) &&
            !groupComp.HasActiveLiftInGroup(groupId, ULS_LiftActionRequest.Lower))
        {
            RefreshLandingCells(cache, groupComp, groupId, landingFast);
            ULS_OverlayDraw.DrawOutlineCached(cache.landingCells, cache.landingOutline,
                ULS_Palette.LandingConflict, ULS_OverlayDraw.AltProblemCell, shader: ShaderDatabase.MetaOverlay);
        }
        else if (cache.landingCells.Count > 0)
        {
            cache.landingCells.Clear();
            cache.landingOutline.Invalidate();
            cache.landingGate.Expire();
        }

        if (drawCells)
        {
            for (int i = 0; i < ULS_ProblemCellCache.KindColors.Length; i++)
            {
                ULS_OverlayDraw.DrawOutlineCached(cache.kindCells[i], cache.kindOutlines[i], ULS_ProblemCellCache.KindColors[i],
                    ULS_OverlayDraw.AltProblemCell, shader: ShaderDatabase.MetaOverlay);
            }
        }

        if (drawFlashes)
        {
            ULS_OverlayDraw.DrawOverhangFlashes(map, cache.bands);
        }
    }

    private static bool RefreshVerdictCells(ULS_ProblemCellCache cache, Building_LiftController controller)
    {
        ULS_GroupLiftVerdict raise = controller.CachedRaiseVerdict;
        ULS_GroupLiftVerdict lower = controller.CachedLowerVerdict;
        if (cache.verdictBuilt && ReferenceEquals(raise, cache.raise) && ReferenceEquals(lower, cache.lower))
        {
            return false;
        }

        cache.raise = raise;
        cache.lower = lower;
        cache.verdictBuilt = true;
        for (int i = 0; i < cache.kindCells.Length; i++)
        {
            cache.kindCells[i].Clear();
            cache.kindOutlines[i].Invalidate();
        }

        controller.CollectGroupAnomalies(TmpAnomalyCells, cache.bands);
        bool any = false;
        int minX = 0, minZ = 0, maxX = 0, maxZ = 0;
        foreach ((IntVec3 cell, ULS_LiftBlockKind kind, _) in TmpAnomalyCells)
        {
            cache.kindCells[ULS_ProblemCellCache.KindIndex(kind)].Add(cell);
            Encapsulate(ref any, ref minX, ref minZ, ref maxX, ref maxZ, cell.x, cell.z, cell.x, cell.z);
        }

        foreach (ULS_OverhangBand band in cache.bands)
        {
            if (band.owner is { Spawned: true })
            {
                CellRect rect = band.owner.OccupiedRect();
                Encapsulate(ref any, ref minX, ref minZ, ref maxX, ref maxZ, rect.minX, rect.minZ, rect.maxX,
                    rect.maxZ);
            }
        }

        cache.anomalyExtent = any ? CellRect.FromLimits(minX, minZ, maxX, maxZ) : CellRect.Empty;
        TmpAnomalyCells.Clear();
        return true;
    }

    private static void RefreshLandingCells(ULS_ProblemCellCache cache,
        ULS_ControllerGroupMapComponent groupComp, int groupId, bool fast)
    {
        int revision = groupComp.GetMembershipRevision(groupId);
        if (revision != cache.landingRevision)
        {
            cache.landingGate.Expire();
        }

        if (!cache.landingGate.Due(fast))
        {
            return;
        }

        cache.landingRevision = revision;
        cache.landingCells.Clear();
        cache.landingOutline.Invalidate();
        using var pooled = new PooledList<(IntVec3 cell, Thing blocker)>(out var raiseHoldHits);
        groupComp.CollectRaiseHoldPreview(groupId, raiseHoldHits);
        foreach ((IntVec3 cell, _) in raiseHoldHits)
        {
            if (TmpLandingConflictSet.Add(cell))
            {
                cache.landingCells.Add(cell);
            }
        }

        TmpLandingConflictSet.Clear();
    }

    private static CellRect GroupCellBounds(ULS_ReadOnlyListView<IntVec3> cells)
    {
        bool any = false;
        int minX = 0, minZ = 0, maxX = 0, maxZ = 0;
        for (int i = 0; i < cells.Count; i++)
        {
            IntVec3 cell = cells[i];
            Encapsulate(ref any, ref minX, ref minZ, ref maxX, ref maxZ, cell.x, cell.z, cell.x, cell.z);
        }

        return any ? CellRect.FromLimits(minX, minZ, maxX, maxZ) : CellRect.Empty;
    }

    private static void Encapsulate(ref bool any, ref int minX, ref int minZ, ref int maxX, ref int maxZ,
        int x0, int z0, int x1, int z1)
    {
        if (!any)
        {
            (minX, minZ, maxX, maxZ, any) = (x0, z0, x1, z1, true);
            return;
        }

        minX = Math.Min(minX, x0);
        minZ = Math.Min(minZ, z0);
        maxX = Math.Max(maxX, x1);
        maxZ = Math.Max(maxZ, z1);
    }

    private static void DrawGroupScanRange(ULS_AutoGroupMapComponent autoComp, int groupId)
    {
        if (!autoComp.TryGetDetectScanCells(groupId, out List<IntVec3> scanCells,
                out ULS_OverlayDraw.ScanBandCache scanBand, out CellRect scanBounds) ||
            !Find.CameraDriver.CurrentViewRect.ExpandedBy(1).Overlaps(scanBounds) ||
            !autoComp.TryGetGroupFilterView(groupId, out ULS_GroupFilterView view))
        {
            return;
        }

        ULS_OverlayDraw.DrawScanBandCached(scanCells, scanBand, view.color);
    }

    private static void DrawGroupGhosts(Map map, ULS_ReadOnlyListView<IntVec3> groupCells)
    {
        foreach (IntVec3 cell in groupCells)
        {
            if (ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
            {
                controller.DrawLoweredGhost();
            }
        }
    }
}
