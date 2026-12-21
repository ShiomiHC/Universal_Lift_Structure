namespace Universal_Lift_Structure;

internal sealed class ULS_TrayHover(int group, int tray, ULS_LoweredRecord record = null, Color? outline = null)
{
    private readonly int frame = RealTime.frameCount;

    internal bool Valid(Building_LiftController selected) => selected.Spawned && (selected.Map == Find.CurrentMap ||
        ULS_MapDrawing.Drawn?.Invoke(selected.Map) == true) &&
        selected.ControllerGroupId == group && frame >= RealTime.frameCount - 1 &&
        selected.Map.GetComponent<ULS_ControllerGroupMapComponent>().TryGetGroupIdAt(selected.Position, out int id) && id == group;

    internal void Draw(Building_LiftController selected)
    {
        using var projection = ULS_MapDrawing.Enter?.Invoke(selected.Map, false);
        if (record != null)
        {
            if (record.thing == null || record.thing.Destroyed) return;
            GenDraw.DrawArrowPointingAt(ULS_MapDrawing.Point(ULS_LoweredPlacement.Footprint(record).CenterVector3));
            TargetHighlighter.Highlight(record.thing, arrow: false);
        }
        else if (outline is Color color) DrawMissing(selected.Map, color);
        else ULS_LowerRoofPreview.DrawHovered([selected]);
    }

    private void DrawMissing(Map map, Color color)
    {
        List<Building_LiftController> missing = new();
        ULS_GroupTrays.CollectMissingMembers(map, group, tray, missing);
        var remaining = missing.Select(c => c.Position).ToHashSet();
        List<IntVec3> area = new();
        foreach (var member in missing)
        {
            if (!remaining.Remove(member.Position)) continue;
            area.Clear();
            area.Add(member.Position);
            for (int i = 0; i < area.Count; i++)
            {
                foreach (var offset in GenAdj.AdjacentCells)
                {
                    var cell = area[i] + offset;
                    if (remaining.Remove(cell)) area.Add(cell);
                }
            }
            if (ULS_MapDrawing.FieldEdges is { } draw) draw(area, color);
            else GenDraw.DrawFieldEdges(area, color);
            int z = area.Min(c => c.z);
            var bottom = area.Where(c => c.z == z);
            float x = (bottom.Min(c => c.x) + bottom.Max(c => c.x)) * 0.5f;
            GenDraw.DrawArrowPointingAt(ULS_MapDrawing.Point(new Vector3(x + 0.5f, 0f, z + 0.5f)));
        }
    }
}
