using System;
using System.Collections;
using HarmonyLib;
using IsoRim;
using RimWorld;
using Verse;
using static Universal_Lift_Structure.ULS_RenderDirty;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimDirtyLayers
{
    private static readonly Func<bool> Shapes = ULS_VisualBinding.Delegate<Func<bool>>(
        typeof(View3D).Assembly.GetType("IsoRim.WallShapes") is { } shapes ? AccessTools.PropertyGetter(shapes, "Any") : null,
        () => Missing("WallShapes.Any"));
    private static readonly ICollection Corners = ReadCorners();

    private static ICollection ReadCorners()
    {
        var field = typeof(View3D).Assembly.GetType("IsoRim.WallPieces") is { } pieces ? AccessTools.Field(pieces, "corners") : null;
        if (field is { IsStatic: true } && field.GetValue(null) is ICollection corners)
        {
            return corners;
        }
        Missing("WallPieces.corners");
        return null;
    }

    private static void Missing(string name) => ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_WallRulesMissing",
        ULS_IsoRimLocate.Member(name));

    internal static void Install()
    {
        CurrentView = () => !View3D.Active ? View.Flat : ULS_IsoRimTakeover.StaticModelView ? View.Model : View.Unmanaged;
        Forward = Floors.MapMeshDirty_Postfix;
        TreeLayer = typeof(SectionLayer_IsoRimTrees);
        TreeAt = Tree;
        Row all = new(Always, Always, Always);
        Row none = new(Never, Never, Never);
        ModelLayers[typeof(SectionLayer_BuildingsDamage)] = new(Damage, Damage, Never, 0, RefillRule.Damage);
        ModelLayers[typeof(SectionLayer_ThingsGeneral)] = new(UnheldPrint, UnheldPrint, Never, 0, RefillRule.Things);
        ModelLayers[typeof(SectionLayer_BridgeProps)] = none;
        Register(typeof(SectionLayer_IsoRimWalls), all, new(Always, Wall, Never));
        Register(typeof(SectionLayer_IsoRimBodies), all, new(Bodies, Bodies, LandBodies, 1));
        Register(typeof(SectionLayer_IsoRimDamage), all, new(Cracks, Damage, Never, 1));
        Register(typeof(SectionLayer_IsoRimRoofs), all, new(Roof, Roof, Never));
        Register(typeof(SectionLayer_IsoRimBridges), all, none);
        Register(typeof(SectionLayer_IsoRimWater), all with { refill = RefillRule.Terrain }, none with { refill = RefillRule.Terrain });
        Register(typeof(SectionLayer_IsoRimSinkHoles), all, none);
        Register(typeof(SectionLayer_IsoRimSpaceDepth), all with { refill = RefillRule.Terrain }, none with { refill = RefillRule.Terrain });
        Register(typeof(SectionLayer_IsoRimSpaceEdges), all with { refill = RefillRule.Terrain }, none with { refill = RefillRule.Terrain });
        Register(typeof(SectionLayer_IsoRimTrees), new(Tree, Tree, Tree), new(Tree, Tree, Tree));
        Register(typeof(SectionLayer_IsoRimEdge), none, none);
        Register(typeof(SectionLayer_ULS_IsoRimShaftWalls), none, none);
        Register(typeof(SectionLayer_ULS_IsoRimShaftFixtures), none, none);
        Register(typeof(SectionLayer_ULS_IsoRimRuinPits), none, none);
        Register(typeof(SectionLayer_ULS_IsoRimLoweredGhosts), none, none);
    }

    private static bool Roof(Notice n, Section section) => Shapes?.Invoke() != false;
    private static bool Wall(Notice n, Section section) => Roof(n, section) || Corners?.Count != 0;
    private static bool Tree(Notice n, Section section)
    {
        if (n.water && n.change == Change.Hide && ULS_LiftPresentation.AnimationActive(section.map) && ULS_IsoRimTakeover.StaticModelView)
        {
            return false;
        }
        foreach (Thing thing in n.map.thingGrid.ThingsListAtFast(n.cell))
        {
            if (thing.Position == n.cell && SectionLayer_IsoRimTrees.Handles(thing))
            {
                return true;
            }
        }
        return false;
    }

    private static bool LandBodies(Notice n, Section section) => !n.water &&
        At(n.map, n.cell, section, SectionLayer_IsoRimBodies.Handles);

    private static bool Bodies(Notice n, Section section)
    {
        foreach (IntVec3 cell in CellRect.SingleCell(n.cell).ExpandedBy(1))
        {
            if (At(n.map, cell, section, SectionLayer_IsoRimBodies.Handles))
            {
                return true;
            }
        }
        return false;
    }

    private static bool Cracks(Notice n, Section section)
    {
        if (Damage(n, section))
        {
            return true;
        }
        foreach (IntVec3 offset in GenAdj.CardinalDirections)
        {
            if (At(n.map, n.cell + offset, section, Damaged))
            {
                return true;
            }
        }
        return false;
    }
}
