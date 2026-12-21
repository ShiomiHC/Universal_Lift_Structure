namespace Universal_Lift_Structure;

[StaticConstructorOnStartup]
internal sealed partial class ULS_RenderDirty
{
    internal enum Change { StartStop, Segment, Hide, Reprint, Threshold, Look, Legacy, Animation, Cover, Registration, WallColumn, Settle }

    internal readonly record struct Notice(Map map, IntVec3 cell, Change change, ulong bits, bool adjacent,
        bool adjacentSections, Building structure, bool south, bool water);

    internal delegate bool Condition(Notice notice, Section section);

    internal enum RefillRule { Always, Things, Damage, Terrain, Held }

    internal readonly record struct Row(Condition startStop, Condition segment, Condition hide, int anchorRadius = -1,
        RefillRule refill = RefillRule.Always);
    internal enum View { Flat, Model, Unmanaged }
    internal static Func<View> CurrentView;
    internal static Action<MapDrawer, IntVec3, ulong> Forward;
    private static int treeIndex = -1;
    internal static Type TreeLayer
    {
        get => treeIndex < 0 ? null : LayerTypes[treeIndex];
        set => treeIndex = Array.IndexOf(LayerTypes, value);
    }
    internal static Condition TreeAt;
    internal static readonly Dictionary<Type, Row> ModelLayers = new();

    internal static void Register(Type type, Row flat, Row model)
    {
        Layers[type] = flat;
        ModelLayers[type] = model;
        Array.Clear(Plans);
    }

    private readonly record struct Entry(int layer, Condition test, int anchorRadius, bool listed);
    private const int PlanColumns = 4;
    private static readonly Entry[][] Plans = new Entry[((int)View.Model + 1) * PlanColumns][];

    private static Entry[] Plan(View view, Change change)
    {
        int column = change switch
        {
            Change.StartStop => 0,
            Change.Segment => 1,
            Change.Hide => 2,
            _ => 3
        };
        return Plans[(int)view * PlanColumns + column] ??= BuildPlan(view, column);
    }

    private static Entry[] BuildPlan(View view, int column)
    {
        var entries = new List<Entry>();
        for (int i = 0; i < LayerTypes.Length; i++)
        {
            if (!Layers.TryGetValue(LayerTypes[i], out Row row))
            {
                entries.Add(new(i, Always, -1, false));
                continue;
            }
            if (view == View.Model && ModelLayers.TryGetValue(LayerTypes[i], out Row model))
            {
                row = model;
            }
            Condition test = column switch
            {
                0 => row.startStop,
                1 => row.segment,
                2 => row.hide,
                _ => Always
            };
            if (test != Never)
            {
                entries.Add(new(i, test, test == Always ? -1 : row.anchorRadius, true));
            }
        }
        return entries.ToArray();
    }

    private static readonly Dictionary<Type, Row> Layers = new()
    {
        [typeof(SectionLayer_EdgeShadows)] = new(UnheldStructure, Never, Never),
        [typeof(SectionLayer_GravshipHull)] = new(Never, Never, Never),
        [typeof(SectionLayer_SubstructureProps)] = new(Never, Never, Never),
        [typeof(SectionLayer_IndoorMask)] = new(Always, Never, Never),
        [typeof(SectionLayer_BuildingsDamage)] = new(Damage, Never, Never, 0, RefillRule.Damage),
        [typeof(SectionLayer_ThingsPowerGrid)] = new(Power, Never, Never),
        [typeof(SectionLayer_ThingsGeneral)] = new(UnheldPrint, Never, Never, 0, RefillRule.Things),
        [typeof(SectionLayer_BridgeProps)] = new(Bridge, Bridge, Never),
        [typeof(SectionLayer_Terrain)] = new(Never, Never, Never),
        [typeof(SectionLayer_TerrainEdges)] = new(Never, Never, Never),
        [typeof(SectionLayer_TerrainScatter)] = new(Never, Never, Never),
        [typeof(SectionLayer_ULS_HeldThings)] = new(Never, Never, Never, refill: RefillRule.Held),
        [typeof(SectionLayer_ULS_HeldSunShadows)] = new(Never, Never, Never),
        [typeof(SectionLayer_ULS_HeldEdgeShadows)] = new(Never, Never, Never),
        [typeof(SectionLayer_ULS_ControllerCover)] = new(Never, Never, Never),
        [typeof(SectionLayer_ULS_ControllerGlow)] = new(Never, Never, Never),
        [typeof(SectionLayer_ULS_WaterDeckUnderside)] = new(Never, Never, Never),
        [typeof(SectionLayer_ULS_OverviewCellMarks)] = new(Never, Never, Never),
        [typeof(SectionLayer_ULS_LoweredGhosts)] = new(Never, Never, Never),
    };

    internal static bool Always(Notice n, Section section) => true;
    internal static bool Never(Notice n, Section section) => false;
    internal static bool UnheldStructure(Notice n, Section section) =>
        n.structure is { Spawned: true } b && b.Map == n.map && !ULS_HeldSet.IsHeld(b);

    private static bool ModelShadow(Notice n, Section section) => n.south
        ? ULS_DrawCompatHooks.SunShadowMeshReplaced?.Invoke() != true : UnheldStructure(n, section);

    internal static bool Damaged(Thing thing) => thing is Building && thing.def.useHitPoints && thing.HitPoints < thing.MaxHitPoints;
    internal static bool Damage(Notice n, Section section) => At(n.map, n.cell, section, Damaged);
    internal static bool UnheldPrint(Notice n, Section section) => At(n.map, n.cell, section, PrintsOutsideHeld);
    private static bool PrintsOutsideHeld(Thing thing) => !ULS_HeldSet.IsHeld(thing) &&
        ULS_HeldSet.PassesThingsLayerFilter(thing, thing.Map, requireAddToMapMesh: true);

    private static bool Power(Notice n, Section section) => (n.bits & (ulong)MapMeshFlagDefOf.PowerGrid) != 0;

    internal static bool At(Map map, IntVec3 cell, Section section, Predicate<Thing> matches)
    {
        if (!cell.InBounds(map))
        {
            return false;
        }
        foreach (Thing thing in map.thingGrid.ThingsListAtFast(cell))
        {
            if (section.CellRect.Contains(thing.Position) && matches(thing))
            {
                return true;
            }
        }
        return false;
    }

    internal static bool Bridge(Notice n, Section section)
    {
        foreach (IntVec3 offset in GenAdj.AdjacentCells)
        {
            IntVec3 near = n.cell + offset;
            if (near.InBounds(n.map) && n.map.terrainGrid.FoundationAt(near)?.bridge == true)
            {
                return true;
            }
        }
        return false;
    }

    private static readonly AccessTools.FieldRef<MapDrawer, Section[,]> Sections =
        ULS_VisualBinding.FieldRef<MapDrawer, Section[,]>("sections",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_MeshFlag_SectionsMissing", ULS_LogLocate.VanillaMember("MapDrawer.sections")));

    private static readonly Type[] LayerTypes = typeof(SectionLayer).AllSubclassesNonAbstract().ToArray();
    private static readonly AccessTools.FieldRef<Section, List<SectionLayer>> SectionLayers =
        ULS_VisualBinding.FieldRef<Section, List<SectionLayer>>("layers",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_MeshFlag_SectionsMissing", ULS_LogLocate.VanillaMember("Section.layers")));

    private (Section section, SectionLayer[] layers)[,] bySection;

    private SectionLayer[] LayersOf(Section section)
    {
        if (bySection == null)
        {
            Section[,] grid = Sections(Map.mapDrawer);
            bySection = new (Section, SectionLayer[])[grid.GetLength(0), grid.GetLength(1)];
        }

        ref var entry = ref bySection[section.botLeft.x / Section.Size, section.botLeft.z / Section.Size];
        if (!ReferenceEquals(entry.section, section))
        {
            var layers = new SectionLayer[LayerTypes.Length];
            foreach (SectionLayer layer in SectionLayers(section))
            {
                int index = Array.IndexOf(LayerTypes, layer.GetType());
                if (index >= 0)
                {
                    layers[index] ??= layer;
                }
            }
            entry = (section, layers);
        }
        return entry.layers;
    }

    static ULS_RenderDirty()
    {
        foreach (Type type in LayerTypes)
        {
            if (type.Assembly != typeof(SectionLayer).Assembly)
            {
                continue;
            }
            if (type.FullName == "Verse.SectionLayer_SunShadows")
            {
                Layers[type] = new(UnheldStructure, Never, Never);
                ModelLayers[type] = new(ModelShadow, Never, Never);
            }
            if (type.FullName == "Verse.SectionLayer_Watergen")
            {
                Layers[type] = new(Never, Never, Never);
            }
        }
    }

    internal static ulong ImmediateFlags => AllFlags | ULS_MapMeshFlagDefOf.ULS_LayerWake;

    internal void Cover(Thing thing)
    {
        ulong bits = MapMeshFlagDefOf.Things;
        if (Damaged(thing))
        {
            bits |= MapMeshFlagDefOf.BuildingsDamage;
        }
        if (ULS_LiftRenderView.PrintsPowerGrid(thing))
        {
            bits |= MapMeshFlagDefOf.PowerGrid;
        }
        if (ULS_HeldSet.IsHeld(thing)) owner.HeldReprint.QueueHeldReprint(thing);
        Notify(Change.Cover, thing.Position, bits);
    }

    internal void HeldShadow(IntVec3 cell) => Notify(Change.Registration, cell, MapMeshFlagDefOf.Buildings, true);

    internal void WallColumn(IntVec3 cell)
    {
        Notify(Change.WallColumn, cell, MapMeshFlagDefOf.Things);
        Wall(cell, adjacent: true);
    }

    private void Notify(Change change, IntVec3 cell, ulong bits, bool adjacent = false,
        bool adjacentSections = false, Building structure = null, bool south = false, bool water = false)
    {
        if (Current.ProgramState != ProgramState.Playing || !cell.InBounds(Map) || Sections == null || SectionLayers == null ||
            Map.mapDrawer == null || Sections(Map.mapDrawer) == null || Map.mapDrawer.SectionAt(cell) == null)
        {
            return;
        }

        Patch_MapDrawer_MapMeshDirty_LiftDrawPlan.Report(owner, cell, bits, adjacent);
        View view = CurrentView?.Invoke() ?? View.Flat;
        if (change == Change.StartStop && view == View.Unmanaged)
        {
            if (!adjacent && (bits & ~(ulong)MapMeshFlagDefOf.Things) != 0)
            {
                Send(new(Map, cell, change, bits & ~(ulong)MapMeshFlagDefOf.Things, false, adjacentSections, structure, south, water), view);
                bits = 0;
            }
            bits |= MapMeshFlagDefOf.Things;
            adjacent = true;
        }

        Send(new(Map, cell, change, bits, adjacent, adjacentSections, structure, south, water), view);
    }

    private void Send(Notice n, View view)
    {
        IntVec3 cell = n.cell;
        ulong bits = n.bits;
        bool adjacent = n.adjacent;
        Forward?.Invoke(Map.mapDrawer, cell, bits);
        if (n.change != Change.Cover && (bits & MapMeshFlagDefOf.Things) != 0)
        {
            n = n with { bits = bits | ULS_MapMeshFlagDefOf.ULS_HeldThings };
        }
        bool exclude = ULS_LiftPresentation.AnimationActive(Map) && view != View.Unmanaged;
        Section home = Map.mapDrawer.SectionAt(cell);
        if ((bits & (ulong)MapMeshFlagDefOf.Things) != 0 && TreeAt != null && TreeAt(n, home) &&
            treeIndex >= 0 && LayersOf(home)[treeIndex] is { } tree)
        {
            Wake(n, home, tree);
        }
        CellRect cells = adjacent && !n.adjacentSections ? CellRect.SingleCell(cell).ExpandedBy(1).ClipInsideMap(Map) : CellRect.SingleCell(cell);
        int extra = n.adjacentSections ? 1 : 0;
        for (int x = Math.Max(0, cells.minX / Section.Size - extra); x <= cells.maxX / Section.Size + extra; x++)
        {
            for (int z = Math.Max(0, cells.minZ / Section.Size - extra); z <= cells.maxZ / Section.Size + extra; z++)
            {
                IntVec3 origin = new(x * Section.Size, 0, z * Section.Size);
                if (origin.InBounds(Map) && Map.mapDrawer.SectionAt(origin) is { } section)
                {
                    Dispatch(n, section, exclude, view);
                }
            }
        }
    }

    private void Dispatch(Notice n, Section section, bool exclude, View view)
    {
        SectionLayer[] layers = LayersOf(section);
        if (!exclude)
        {
            foreach (SectionLayer layer in layers)
            {
                if (layer != null && (layer.relevantChangeTypes & n.bits) != 0)
                {
                    Wake(n, section, layer);
                }
            }
            return;
        }

        foreach (Entry entry in Plan(view, n.change))
        {
            SectionLayer layer = layers[entry.layer];
            if (layer == null || (layer.relevantChangeTypes & n.bits) == 0)
            {
                continue;
            }
            if (!entry.listed)
            {
                Unknown(LayerTypes[entry.layer], n);
            }
            else if (entry.anchorRadius >= 0)
            {
                if (section.CellRect.Contains(n.cell))
                {
                    WakeAnchors(n, entry.layer, entry.test, entry.anchorRadius);
                }
                continue;
            }
            else if (!entry.test(n, section))
            {
                continue;
            }
            Wake(n, section, layer);
        }
    }

    private void WakeAnchors(Notice n, int index, Condition test, int radius)
    {
        using var _ = new PooledHashSet<Section>(out var seen);
        foreach (IntVec3 cell in CellRect.SingleCell(n.cell).ExpandedBy(radius).ClipInsideMap(n.map))
        {
            foreach (Thing thing in n.map.thingGrid.ThingsListAtFast(cell))
            {
                Section target = n.map.mapDrawer.SectionAt(thing.Position);
                if (target != null && seen.Add(target) && LayersOf(target)[index] is { } layer &&
                    (layer.relevantChangeTypes & n.bits) != 0 && test(n, target))
                {
                    Wake(n, target, layer);
                }
            }
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void Unknown(Type type, Notice n)
    {
        if (type.Assembly == typeof(SectionLayer).Assembly || type.Assembly == TreeLayer?.Assembly)
        {
            ULS_LogText.ReportOnce("ULS_Log_Warning_Visual_MeshFlag_UnknownLayer", type.GetHashCode(), type.FullName, n.change);
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void Wake(Notice n, Section section, SectionLayer layer)
    {
        layer.Dirty = true;
        ULS_MapDrawing.Wake?.Invoke(n.map, section, layer);
        section.dirtyFlags |= ULS_MapMeshFlagDefOf.ULS_LayerWake;
    }
}
