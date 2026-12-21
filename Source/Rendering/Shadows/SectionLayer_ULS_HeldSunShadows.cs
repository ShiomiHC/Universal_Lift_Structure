namespace Universal_Lift_Structure;

public sealed class SectionLayer_ULS_HeldSunShadows : SectionLayer_Dynamic
{
    private static readonly Color32 LowVertexColor = new Color32(0, 0, 0, 0);


    public SectionLayer_ULS_HeldSunShadows(Section section)
        : base(section)
    {
        relevantChangeTypes = (ulong)MapMeshFlagDefOf.Buildings | ULS_MapMeshFlagDefOf.ULS_HeldSunShadows;
    }

    public override bool Visible => Map is { } map && ULS_VanillaShadowGates.SunShadowVisible(map);

    internal Section OwnerSection => section;

    public override bool ShouldDrawDynamic(CellRect view)
    {
        return ULS_DrawCompatHooks.HeldSunShadowShouldDraw?.Invoke(this) ??
               (SunShadowsViewRect == null || section.CellRect.Overlaps(SunShadowsViewRect(section.map, view)));
    }

    private static readonly Func<Map, CellRect, CellRect> SunShadowsViewRect =
        ULS_VisualBinding.Delegate<Func<Map, CellRect, CellRect>>(
            AccessTools.Method("Verse.SectionLayer_SunShadows:GetSunShadowsViewRect"),
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_HeldSunShadow_ViewRectMissing",
                ULS_LogLocate.VanillaMember("SectionLayer_SunShadows.GetSunShadowsViewRect")));

    public override CellRect GetBoundaryRect()
    {
        return new CellRect(0, 0, section.map.Size.x, section.map.Size.z);
    }

    public override void DrawLayer()
    {
        RefreshSubMeshBounds();
        base.DrawLayer();
    }

    internal static bool PrintsCell(ULS_ControllerGroupMapComponent groupComp, Building building)
    {
        return building != null && building.def.staticSunShadowHeight > 0f && ULS_HeldSet.IsHeld(building) &&
               !groupComp.RenderView.IsInFlightStructure(building);
    }

    public override void Regenerate()
    {
        if (!MatBases.SunShadow.shader.isSupported)
        {
            return;
        }

        ULS_MapComps.TryGet(Map, out ULS_ControllerGroupMapComponent groupComp, out _);
        if (!ULS_VanillaShadowGates.SunShadowLayerBuilt(Map) ||
            ULS_DrawCompatHooks.SunShadowMeshReplaced?.Invoke() == true)
        {
            ClearSubMeshes(MeshParts.All);
            groupComp?.RenderView.NoteSunShadowLayerRegenerated(section, this, held: true);
            return;
        }

        LayerSubMesh subMesh = GetSubMesh(MatBases.SunShadow);
        subMesh.Clear(MeshParts.All);
        if (groupComp != null && ULS_LiftPresentation.AnimationActive(Map))
        {
            PrintHeldCells(subMesh, groupComp);
        }

        ULS_DrawCompatHooks.HeldSunShadowAppend?.Invoke(this, subMesh);
        if (subMesh.verts.Count > 0)
        {
            subMesh.FinalizeMesh(MeshParts.Verts | MeshParts.Tris | MeshParts.Colors);
            subMesh.mesh.bounds = new Bounds(Vector3.zero, new Vector3(1000f, 1000f, 1000f));
        }

        groupComp?.RenderView.NoteSunShadowLayerRegenerated(section, this, held: true);
    }

    private void PrintHeldCells(LayerSubMesh subMesh, ULS_ControllerGroupMapComponent groupComp)
    {
        Map map = Map;
        Building[] edifices = map.edificeGrid.InnerArray;
        CellIndices cellIndices = map.cellIndices;
        float y = AltitudeLayer.Shadows.AltitudeFor();
        CellRect rect = section.CellRect;
        for (int i = rect.minX; i <= rect.maxX; i++)
        {
            for (int j = rect.minZ; j <= rect.maxZ; j++)
            {
                Building building = edifices[cellIndices.CellToIndex(i, j)];
                if (!PrintsCell(groupComp, building))
                {
                    continue;
                }

                float height = building.def.staticSunShadowHeight;
                Color32 high = new Color32(0, 0, 0, (byte)(255f * height));
                int count = subMesh.verts.Count;
                subMesh.verts.Add(new Vector3(i, y, j));
                subMesh.verts.Add(new Vector3(i, y, j + 1));
                subMesh.verts.Add(new Vector3(i + 1, y, j + 1));
                subMesh.verts.Add(new Vector3(i + 1, y, j));
                subMesh.colors.Add(LowVertexColor);
                subMesh.colors.Add(LowVertexColor);
                subMesh.colors.Add(LowVertexColor);
                subMesh.colors.Add(LowVertexColor);
                int count2 = subMesh.verts.Count;
                subMesh.tris.Add(count2 - 4);
                subMesh.tris.Add(count2 - 3);
                subMesh.tris.Add(count2 - 2);
                subMesh.tris.Add(count2 - 4);
                subMesh.tris.Add(count2 - 2);
                subMesh.tris.Add(count2 - 1);
                if (i > 0)
                {
                    Building west = edifices[cellIndices.CellToIndex(i - 1, j)];
                    if (west == null || west.def.staticSunShadowHeight < height)
                    {
                        int count3 = subMesh.verts.Count;
                        subMesh.verts.Add(new Vector3(i, y, j));
                        subMesh.verts.Add(new Vector3(i, y, j + 1));
                        subMesh.colors.Add(high);
                        subMesh.colors.Add(high);
                        subMesh.tris.Add(count + 1);
                        subMesh.tris.Add(count);
                        subMesh.tris.Add(count3);
                        subMesh.tris.Add(count3);
                        subMesh.tris.Add(count3 + 1);
                        subMesh.tris.Add(count + 1);
                    }
                }

                if (i < map.Size.x - 1)
                {
                    Building east = edifices[cellIndices.CellToIndex(i + 1, j)];
                    if (east == null || east.def.staticSunShadowHeight < height)
                    {
                        int count4 = subMesh.verts.Count;
                        subMesh.verts.Add(new Vector3(i + 1, y, j + 1));
                        subMesh.verts.Add(new Vector3(i + 1, y, j));
                        subMesh.colors.Add(high);
                        subMesh.colors.Add(high);
                        subMesh.tris.Add(count + 2);
                        subMesh.tris.Add(count4);
                        subMesh.tris.Add(count4 + 1);
                        subMesh.tris.Add(count4 + 1);
                        subMesh.tris.Add(count + 3);
                        subMesh.tris.Add(count + 2);
                    }
                }

                if (j > 0)
                {
                    Building south = edifices[cellIndices.CellToIndex(i, j - 1)];
                    if (south == null || south.def.staticSunShadowHeight < height)
                    {
                        int count5 = subMesh.verts.Count;
                        subMesh.verts.Add(new Vector3(i, y, j));
                        subMesh.verts.Add(new Vector3(i + 1, y, j));
                        subMesh.colors.Add(high);
                        subMesh.colors.Add(high);
                        subMesh.tris.Add(count);
                        subMesh.tris.Add(count + 3);
                        subMesh.tris.Add(count5);
                        subMesh.tris.Add(count + 3);
                        subMesh.tris.Add(count5 + 1);
                        subMesh.tris.Add(count5);
                    }
                }
            }
        }
    }
}
