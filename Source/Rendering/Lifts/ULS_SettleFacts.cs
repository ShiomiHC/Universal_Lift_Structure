namespace Universal_Lift_Structure;

internal sealed class ULS_SettleFacts(Map owner)
{
    private readonly Map map = owner;
    internal readonly HashSet<Thing> held = new();
    internal readonly HashSet<Section> printed = new();
    internal readonly HashSet<Section> damaged = new();
    internal readonly HashSet<Section> terrain = new();
    internal readonly HashSet<Section> wholeHeld = new();
    internal readonly Dictionary<Section, ulong> unknown = new();

    private CellRect area;
    private bool switching;
    private readonly List<(Section section, ulong bits, bool held)> pending = new();

    internal void Record(Section section, ulong bits, bool touchesHeld, CellRect changed, bool unconditional)
    {
        if (unconditional || !switching || changed.minX < area.minX || changed.maxX > area.maxX ||
            changed.minZ < area.minZ || changed.maxZ > area.maxZ)
        {
            Unknown(section, bits, touchesHeld);
        }
        else
        {
            pending.Add((section, bits, touchesHeld));
        }
    }

    private void Unknown(Section section, ulong bits, bool touchesHeld)
    {
        unknown[section] = unknown.GetValueOrDefault(section) | bits;
        if (touchesHeld) wholeHeld.Add(section);
    }

    private void Collect(CellRect cells)
    {
        foreach (IntVec3 cell in cells)
        {
            foreach (Thing thing in map.thingGrid.ThingsListAtFast(cell))
            {
                if (ULS_HeldSet.IsHeld(thing))
                {
                    held.Add(thing);
                }
                else if (ULS_HeldSet.PassesThingsLayerFilter(thing, map, requireAddToMapMesh: true))
                {
                    printed.Add(map.mapDrawer.SectionAt(thing.Position));
                }
                if (ULS_RenderDirty.Damaged(thing)) damaged.Add(map.mapDrawer.SectionAt(thing.Position));
            }
        }
    }

    private void GroundChanged(IntVec3 cell)
    {
        foreach (IntVec3 near in CellRect.SingleCell(cell).ExpandedBy(1).ClipInsideMap(map))
        {
            terrain.Add(map.mapDrawer.SectionAt(near));
        }
    }

    private readonly record struct Ground(TerrainDef surface, TerrainDef foundation, TerrainDef bed);
    private Ground At(IntVec3 cell) => new(map.terrainGrid.TerrainAt(cell), map.terrainGrid.FoundationAt(cell),
        map.terrainGrid.BaseTerrainAt(cell));

    internal readonly ref struct Transfer
    {
        private readonly ULS_SettleFacts facts;
        private readonly Thing thing;
        private readonly bool raising;
        private readonly PooledList<Ground> before;

        internal Transfer(ULS_SettleFacts facts, Thing thing, ULS_LoweredRecord record = null)
        {
            if (facts == null) return;
            this.facts = facts;
            this.thing = thing;
            raising = record != null;
            facts.area = (raising ? ULS_LoweredPlacement.Footprint(record) : thing.OccupiedRect()).ExpandedBy(1);
            facts.area.ClipInsideMap(facts.map);
            facts.Collect(facts.area);
            before = new PooledList<Ground>(out var ground);
            foreach (IntVec3 cell in facts.area) ground.Add(facts.At(cell));
            facts.switching = true;
        }

        public void Dispose()
        {
            if (facts == null) return;
            facts.switching = false;
            bool landed = thing.Spawned && thing.Map == facts.map;
            if (raising && !landed)
            {
                foreach (var notice in facts.pending) facts.Unknown(notice.section, notice.bits, notice.held);
            }
            facts.pending.Clear();
            CellRect after = landed ? thing.OccupiedRect().ExpandedBy(1) : facts.area;
            after.ClipInsideMap(facts.map);
            facts.Collect(after);
            int index = 0;
            foreach (IntVec3 cell in facts.area)
            {
                if (before.List[index++] != facts.At(cell)) facts.GroundChanged(cell);
            }
            before.Dispose();
            foreach (IntVec3 cell in after)
            {
                if (!facts.area.Contains(cell)) facts.GroundChanged(cell);
            }
        }
    }
}
