namespace Universal_Lift_Structure;

internal static class ULS_PowerRangeOverlay
{
    [ULS_ScratchBuffer]
    private static readonly HashSet<ULS_PowerBlock> TmpDrawn = new();

    internal static void Draw(Map map, bool allBlocks, bool selected)
    {
        if (!allBlocks && !selected)
        {
            return;
        }

        TmpDrawn.Clear();
        CellRect view = Find.CameraDriver.CurrentViewRect.ExpandedBy(1);
        if (selected)
        {
            List<object> selectedObjects = Find.Selector.SelectedObjects;
            for (int i = 0; i < selectedObjects.Count; i++)
            {
                if (selectedObjects[i] is Thing { Spawned: true } thing && thing.Map == map &&
                    thing.TryGetComp<Comp_ULS_LiftDrive>() is { block: { } block })
                {
                    DrawBlock(map, block, view);
                }
            }
        }

        if (allBlocks)
        {
            ULS_ReadOnlyListView<ULS_PowerBlock> blocks = map.GetComponent<ULS_PowerSupplyMapComponent>().Blocks;
            for (int i = 0; i < blocks.Count; i++)
            {
                DrawBlock(map, blocks[i], view);
            }
        }

        TmpDrawn.Clear();
    }

    private static void DrawBlock(Map map, ULS_PowerBlock block, CellRect view)
    {
        if (!TmpDrawn.Add(block))
        {
            return;
        }

        block.EnsureRange(map);
        if (block.rangeCells.Count == 0 || !view.Overlaps(block.rangeBounds))
        {
            return;
        }

        Color color = ULS_Palette.PowerRange;
        color.a = ULS_OverlayDraw.SelectedOutlineAlpha;
        ULS_OverlayDraw.DrawOutlineCached(block.rangeCells, block.rangeOutline, color, ULS_OverlayDraw.AltPowerRange,
            shader: ShaderDatabase.MetaOverlay);
    }
}
