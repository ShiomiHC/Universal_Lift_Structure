namespace Universal_Lift_Structure;

public partial class ULS_ControllerGroupMapComponent
{
    private sealed class GroupLabelAnchors
    {
        public int membershipRevision;
        public Rot4 facing;
        public readonly List<IntVec3> cells = new();
    }

    private readonly Dictionary<int, GroupLabelAnchors> labelAnchorsByGroupId = new();

    private readonly Dictionary<(int groupId, ULS_GroupComposition composition, int kind, bool shortLabel), string>
        labelTextByInputs = new();

    [ULS_ScratchBuffer]
    private static readonly List<int> TmpLabelGroupIds = new();
    [ULS_ScratchBuffer]
    private static readonly List<int> TmpSelectedLabelGroupIds = new();
    [ULS_ScratchBuffer]
    private static readonly HashSet<IntVec3> TmpComponentRemaining = new();
    [ULS_ScratchBuffer]
    private static readonly List<IntVec3> TmpComponentCells = new();
    [ULS_ScratchBuffer]
    private static readonly Queue<IntVec3> TmpComponentFrontier = new();

    public override void MapComponentOnGUI()
    {
        if (Find.ScreenshotModeHandler.Active || Event.current.type != EventType.Repaint)
        {
            return;
        }

        ULS_OverlayWhen all = ULS_OverlayLayers.ActiveAllGroups();
        ULS_OverlayLayers.CollectSelectedGroupIds(map, TmpSelectedLabelGroupIds);
        if (all != ULS_OverlayWhen.None)
        {
            GetAllGroupIds(TmpLabelGroupIds);
        }
        else
        {
            TmpLabelGroupIds.AddRange(TmpSelectedLabelGroupIds);
        }

        if (TmpLabelGroupIds.Count == 0)
        {
            TmpSelectedLabelGroupIds.Clear();
            return;
        }

        ULS_AutoGroupMapComponent autoComp = AutoComp;
        CellRect view = map == ULS_MapDrawing.projectedMap ? CellRect.WholeMap(map) : Find.CameraDriver.CurrentViewRect;
        foreach (int groupId in TmpLabelGroupIds)
        {
            ULS_GroupLabelStyle style =
                ULS_OverlayLayers.LabelStyle(all, TmpSelectedLabelGroupIds.Contains(groupId));
            if (style == ULS_GroupLabelStyle.None)
            {
                continue;
            }

            List<IntVec3> anchors = GetLabelAnchors(groupId);
            if (anchors.Count == 0)
            {
                continue;
            }

            Color color = IsGroupDisabled(groupId) ? ULS_Palette.DisabledLabel : Color.white;
            string text = style == ULS_GroupLabelStyle.Short
                ? GroupShortLabelText(autoComp, groupId)
                : GroupLabelText(autoComp, groupId);
            foreach (IntVec3 cell in anchors)
            {
                if (view.Contains(cell))
                {
                    GenMapUI.DrawThingLabel(LabelPosBelow(cell), text, color);
                }
            }
        }

        TmpLabelGroupIds.Clear();
        TmpSelectedLabelGroupIds.Clear();
    }

    internal string GroupShortLabelText(ULS_AutoGroupMapComponent autoComp, int groupId)
    {
        ULS_GroupComposition composition = autoComp.GetGroupComposition(groupId);
        var key = (groupId, composition, -1, true);
        if (!labelTextByInputs.TryGetValue(key, out string text))
        {
            text = (composition switch
            {
                ULS_GroupComposition.Auto => "ULS_Map_GroupShortLabel_Auto",
                _ => "ULS_Map_GroupShortLabel_Manual"
            }).Translate(groupId);
            labelTextByInputs[key] = text;
        }

        return text;
    }

    internal string GroupLabelText(ULS_AutoGroupMapComponent autoComp, int groupId)
    {
        ULS_GroupComposition composition = autoComp.GetGroupComposition(groupId);
        int kindKey = autoComp.TryGetGroupKind(groupId, out ULS_PassageGroupKind kind) ? (int)kind : -1;
        var key = (groupId, composition, kindKey, false);
        if (labelTextByInputs.TryGetValue(key, out string text))
        {
            return text;
        }

        string compositionText = composition switch
        {
            ULS_GroupComposition.Auto => "ULS_Map_GroupLabel_Auto".Translate(),
            _ => "ULS_Map_GroupLabel_Manual".Translate()
        };

        if (kindKey < 0)
        {
            text = "ULS_Map_GroupLabel_NoMode".Translate(compositionText, groupId);
        }
        else
        {
            text = "ULS_Map_GroupLabel_WithMode".Translate(compositionText, groupId, ULS_AutoGroupMarker.ModeLabel(kind));
        }

        labelTextByInputs[key] = text;
        return text;
    }

    private List<IntVec3> GetLabelAnchors(int groupId)
    {
        int revision = GetMembershipRevision(groupId);
        Rot4 facing = ULS_MapDrawing.Print;
        if (!labelAnchorsByGroupId.TryGetValue(groupId, out GroupLabelAnchors anchors))
        {
            anchors = new GroupLabelAnchors { membershipRevision = -1 };
            labelAnchorsByGroupId[groupId] = anchors;
        }

        if (anchors.membershipRevision == revision && anchors.facing == facing)
        {
            return anchors.cells;
        }

        anchors.membershipRevision = revision;
        anchors.facing = facing;
        anchors.cells.Clear();
        using var pooled = new PooledList<IntVec3>(out var groupCells);
        CopyGroupControllerCells(groupId, groupCells);
        if (groupCells.Count == 0)
        {
            return anchors.cells;
        }

        TmpComponentRemaining.Clear();
        TmpComponentRemaining.UnionWith(groupCells);
        foreach (IntVec3 seed in groupCells)
        {
            if (!TmpComponentRemaining.Remove(seed))
            {
                continue;
            }

            TmpComponentCells.Clear();
            TmpComponentFrontier.Enqueue(seed);
            while (TmpComponentFrontier.Count > 0)
            {
                IntVec3 cell = TmpComponentFrontier.Dequeue();
                TmpComponentCells.Add(cell);
                for (int i = 0; i < 4; i++)
                {
                    IntVec3 neighbor = cell + GenAdj.CardinalDirections[i];
                    if (TmpComponentRemaining.Remove(neighbor))
                    {
                        TmpComponentFrontier.Enqueue(neighbor);
                    }
                }
            }

            anchors.cells.Add(BottomOfCentralColumn(TmpComponentCells, facing));
        }

        TmpComponentCells.Clear();
        return anchors.cells;
    }

    private static Vector2 LabelPosBelow(IntVec3 cell)
    {
        Vector3 world = ULS_MapDrawing.Point(cell.ToVector3ShiftedWithAltitude(AltitudeLayer.MetaOverlays));
        world.z -= 0.5f;
        Vector2 screen = Find.Camera.WorldToScreenPoint(world) / Prefs.UIScale;
        screen.y = UI.screenHeight - screen.y;
        return screen;
    }

    private static IntVec3 BottomOfCentralColumn(List<IntVec3> cells, Rot4 facing)
    {
        float sumX = 0f;
        foreach (IntVec3 cell in cells)
        {
            sumX += cell.RotatedBy(facing).x;
        }

        float centerX = sumX / cells.Count;
        IntVec3 best = cells[0].RotatedBy(facing);
        foreach (IntVec3 mapCell in cells)
        {
            IntVec3 cell = mapCell.RotatedBy(facing);
            float dx = Math.Abs(cell.x - centerX);
            float bestDx = Math.Abs(best.x - centerX);
            if (dx < bestDx || (dx == bestDx && (cell.x < best.x || (cell.x == best.x && cell.z < best.z))))
            {
                best = cell;
            }
        }

        return best.RotatedBy(new Rot4((4 - facing.AsInt) % 4));
    }
}
