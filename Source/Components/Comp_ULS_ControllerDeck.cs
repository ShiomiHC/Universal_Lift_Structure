namespace Universal_Lift_Structure;

public class CompProperties_ULS_ControllerDeck : CompProperties
{
    public bool exposesWaterWhenLowered;

    public CompProperties_ULS_ControllerDeck()
    {
        compClass = typeof(Comp_ULS_ControllerDeck);
    }
}


public class ULS_DisplacedTerrain : IExposable
{
    public TerrainDef floor;

    public ColorDef floorColor;

    public void ExposeData()
    {
        Scribe_Defs.Look(ref floor, "floor");
        Scribe_Defs.Look(ref floorColor, "floorColor");
    }
}


public partial class Comp_ULS_ControllerDeck : ThingComp
{
    private ULS_DisplacedTerrain displaced;

    public CompProperties_ULS_ControllerDeck Props => (CompProperties_ULS_ControllerDeck)props;

    public bool ExposesWaterWhenLowered => Props.exposesWaterWhenLowered;

    internal ULS_DisplacedTerrain Displaced => displaced;


    public TerrainDef TerrainAfterLowerAt(Map map, IntVec3 cell)
    {
        return displaced?.floor ?? map.terrainGrid.TopTerrainAt(cell);
    }

    internal bool LosesSupportAt(Map map, Thing thing, IntVec3 cell)
    {
        return map.terrainGrid.FoundationAt(cell) == ULS_TerrainDefOf.ULS_LiftBase &&
               RemovalBlocks(thing, map, cell);
    }

    public bool RemovalBlocks(ThingDef buildDef, Map map, IntVec3 cell)
    {
        return RemovalBlocks(buildDef, TerrainAfterLowerAt(map, cell));
    }

    internal static bool RemovalBlocks(ThingDef buildDef, TerrainDef after)
    {
        TerrainAffordanceDef needed = buildDef.terrainAffordanceNeeded;
        return needed != null && !after.affordances.Contains(needed);
    }

    public bool RemovalBlocks(Thing thing, Map map, IntVec3 cell)
    {
        return ULS_LoweredContents.IsStructure(thing) && RemovalBlocks(BuildDefOf(thing), map, cell);
    }

    internal static bool LowerWouldStrand(Map map, IntVec3 cell, Building_LiftController controller)
    {
        if (!UniversalLiftStructureMod.Settings.requireWaterDeckSupport)
        {
            return false;
        }

        TerrainDef after = controller?.GetComp<Comp_ULS_ControllerDeck>() is { } deck
            ? deck.TerrainAfterLowerAt(map, cell)
            : map.terrainGrid.TopTerrainAt(cell);
        List<Thing> things = cell.GetThingList(map);
        for (int i = 0; i < things.Count; i++)
        {
            Thing thing = things[i];
            if (!Building_LiftController.IsControllerOrBuild(thing) && ULS_LoweredContents.IsStructure(thing) &&
                RemovalBlocks(BuildDefOf(thing), after))
            {
                return true;
            }
        }

        return false;
    }

    public static ThingDef BuildDefOf(Thing thing)
    {
        return thing switch
        {
            Blueprint_Build blueprintBuild => blueprintBuild.BuildDef,
            Blueprint_Install blueprintInstall => blueprintInstall.MiniToInstallOrBuildingToReinstall.def,
            Frame frame => frame.BuildDef,
            _ => thing.def
        };
    }

    public static bool IsWaterVariant(Building_LiftController controller)
    {
        return controller.TryGetComp<Comp_ULS_ControllerDeck>() is { ExposesWaterWhenLowered: true };
    }

    public static bool IsWaterVariantDef(ThingDef def)
    {
        return def.GetCompProperties<CompProperties_ULS_ControllerDeck>() is { exposesWaterWhenLowered: true };
    }

    internal static bool IsBridgeCell(Map map, IntVec3 cell, out bool overVacuum)
    {
        TerrainGrid grid = map.terrainGrid;
        overVacuum = false;
        if (grid.FoundationAt(cell) is not { bridge: true })
        {
            return false;
        }

        overVacuum = grid.BaseTerrainAt(cell).exposesToVacuum;
        return true;
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Deep.Look(ref displaced, "displaced");
    }

    internal void AdoptDisplacedFrom(Comp_ULS_ControllerDeck source)
    {
        if (source == null)
        {
            return;
        }

        displaced = source.displaced;
        source.displaced = null;
    }


    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);

        if (!respawningAfterLoad)
        {
            SyncToLoweredState(parent.Map);
        }
    }


    public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
    {
        base.PostDeSpawn(map, mode);

        if (ULS_ControllerReplace.IsReplacing(parent))
        {
            return;
        }

        if (map == null)
        {
            return;
        }

        IntVec3 pos = parent.Position;
        if (!pos.InBounds(map))
        {
            return;
        }

        bool isRealDestroy = mode is DestroyMode.KillFinalize
                                  or DestroyMode.Deconstruct
                                  or DestroyMode.FailConstruction;
        if (isRealDestroy)
        {
            Building edifice = pos.GetEdifice(map);
            if (edifice != null && edifice != parent && !edifice.Destroyed && edifice.def.destroyable &&
                LosesSupportAt(map, edifice, pos))
            {
                edifice.Kill();
            }
        }

        RemoveDeck(map, pos);
    }


    public void OnRaiseStarted()
    {
        OnRaiseStarted(parent.Map);
    }

    internal void OnRaiseStarted(Map map)
    {
        EnsureDeckLaid(map);

        if (ExposesWaterWhenLowered && parent.Position.GetPlant(map) is { Destroyed: false } plant)
        {
            plant.Destroy();
        }
    }


    public void OnLowerCompleted()
    {
        OnLowerCompleted(parent.Map);
    }

    internal void OnLowerCompleted(Map map)
    {
        if (ExposesWaterWhenLowered)
        {
            RemoveDeck(map, parent.Position);
        }
    }


    public void SyncToLoweredState()
    {
        SyncToLoweredState(parent.Map);
    }

    internal void SyncToLoweredState(Map map)
    {
        if (parent is not Building_LiftController controller)
        {
            return;
        }

        SyncToPhase(map, controller.LiftPhase);
    }

    private void SyncToPhase(Map map, ULS_LiftPhase phase)
    {
        if (ExposesWaterWhenLowered && phase != ULS_LiftPhase.Raised)
        {
            if (map != null && parent.Position.InBounds(map) && DemolishFoundation(map, parent.Position))
            {
                map.terrainGrid.RemoveFoundation(parent.Position, doLeavings: false);
            }

            RemoveDeck(map, parent.Position);
            return;
        }

        EnsureDeckLaid(map);
    }


    private void EnsureDeckLaid(Map map)
    {
        if (map == null)
        {
            return;
        }

        IntVec3 pos = parent.Position;
        if (!pos.InBounds(map))
        {
            return;
        }

        TerrainGrid grid = map.terrainGrid;
        if (grid.FoundationAt(pos) == ULS_TerrainDefOf.ULS_LiftBase)
        {
            return;
        }

        DemolishFoundation(map, pos);

        if (grid.UnderTerrainAt(pos) != null)
        {
            if (grid.TempTerrainAt(pos) != null)
            {
                grid.RemoveTempTerrain(pos, doLeavings: false, preventDestroyEffects: true);
            }

            displaced ??= new ULS_DisplacedTerrain();
            displaced.floor = grid.TopTerrainAt(pos);
            displaced.floorColor = grid.ColorAt(pos);
            grid.RemoveTopLayer(pos, doLeavings: false);
        }

        if (grid.FoundationAt(pos) is { IsSubstructure: true })
        {
            return;
        }

        grid.SetTerrain(pos, ULS_TerrainDefOf.ULS_LiftBase);
    }


    private static bool DemolishFoundation(Map map, IntVec3 pos)
    {
        TerrainGrid grid = map.terrainGrid;
        TerrainDef foundation = grid.FoundationAt(pos);
        if (foundation == null || foundation == ULS_TerrainDefOf.ULS_LiftBase || foundation.IsSubstructure)
        {
            return false;
        }

        if (grid.UnderTerrainAt(pos) != null)
        {
            if (grid.TempTerrainAt(pos) != null)
            {
                grid.RemoveTempTerrain(pos, doLeavings: false, preventDestroyEffects: true);
            }

            TerrainDef floor = grid.TopTerrainAt(pos);
            grid.RemoveTopLayer(pos, doLeavings: false);
            RefundTerrain(floor, pos, map);
        }

        RefundTerrain(foundation, pos, map);
        if (grid.ColorAt(pos) != null)
        {
            grid.SetTerrainColor(pos, null);
        }

        map.designationManager.TryRemoveDesignation(pos, DesignationDefOf.RemoveFoundation);
        return true;
    }

    private static void RefundTerrain(TerrainDef terrain, IntVec3 cell, Map map)
    {
        if (Current.ProgramState == ProgramState.Playing)
        {
            GenLeaving.DoLeavingsFor(terrain, cell, map);
            return;
        }

        LongEventHandler.ExecuteWhenFinished(() => GenLeaving.DoLeavingsFor(terrain, cell, map));
    }


    private void RemoveDeck(Map map, IntVec3 pos)
    {
        if (map == null || !pos.InBounds(map))
        {
            return;
        }

        TerrainGrid grid = map.terrainGrid;
        if (grid.FoundationAt(pos) != ULS_TerrainDefOf.ULS_LiftBase)
        {
            return;
        }

        ULS_DisplacedTerrain record = displaced;
        displaced = null;
        grid.RemoveFoundation(pos, doLeavings: false);

        if (record?.floor != null)
        {
            grid.SetTerrain(pos, record.floor);
            if (record.floorColor != null)
            {
                grid.SetTerrainColor(pos, record.floorColor);
            }
        }
    }
}
