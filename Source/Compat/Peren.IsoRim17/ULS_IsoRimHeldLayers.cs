using System;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimHeldLayers
{
    internal static void Register()
    {
        IsoRim.Api.FlyLayer(typeof(SectionLayer_ULS_HeldThings));
        IsoRim.Api.NotGeometryLayer(typeof(SectionLayer_ULS_HeldSunShadows));
        IsoRim.Api.NotGeometryLayer(typeof(SectionLayer_ULS_HeldEdgeShadows));
        ULS_DrawCompatHooks.HeldSunShadowAppend = AppendNorthStrips;
        ULS_DrawCompatHooks.HeldSunShadowShouldDraw = layer =>
        {
            bool result = false;
            return IsoRim.Floors.SunShadowsShouldDraw_Prefix(layer, ref result) ? null : result;
        };
    }

    private static void AppendNorthStrips(SectionLayer layer, LayerSubMesh subMesh)
    {
        if (!IsoRim.View3D.Active || subMesh.verts.Count == 0 || layer is not SectionLayer_ULS_HeldSunShadows held ||
            held.OwnerSection is not { map: { } map } section ||
            !ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            return;
        }

        float y = AltitudeLayer.Shadows.AltitudeFor();
        Color32 low = new Color32(0, 0, 0, 0);
        int maxX = Math.Min(section.botLeft.x + Section.Size, map.Size.x);
        int maxZ = Math.Min(section.botLeft.z + Section.Size, map.Size.z);
        for (int i = section.botLeft.x; i < maxX; i++)
        {
            for (int j = section.botLeft.z; j < maxZ; j++)
            {
                Building building = map.edificeGrid[new IntVec3(i, 0, j)];
                if (!SectionLayer_ULS_HeldSunShadows.PrintsCell(groupComp, building) || j >= map.Size.z - 1)
                {
                    continue;
                }

                float height = building.def.staticSunShadowHeight;
                Building north = ULS_SunShadowSkip.NullIfInFlight(map.edificeGrid[new IntVec3(i, 0, j + 1)]);
                if (north != null && north.def.staticSunShadowHeight >= height)
                {
                    continue;
                }

                Color32 high = new Color32(0, 0, 0, (byte)(255f * height));
                int count = subMesh.verts.Count;
                subMesh.verts.Add(new Vector3(i, y, j + 1));
                subMesh.verts.Add(new Vector3(i + 1, y, j + 1));
                subMesh.verts.Add(new Vector3(i, y, j + 1));
                subMesh.verts.Add(new Vector3(i + 1, y, j + 1));
                subMesh.colors.Add(low);
                subMesh.colors.Add(low);
                subMesh.colors.Add(high);
                subMesh.colors.Add(high);
                subMesh.tris.Add(count);
                subMesh.tris.Add(count + 2);
                subMesh.tris.Add(count + 3);
                subMesh.tris.Add(count);
                subMesh.tris.Add(count + 3);
                subMesh.tris.Add(count + 1);
            }
        }
    }
}
