using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(IsoRim.Patches), nameof(IsoRim.Patches.SunShadowsRegenerate_Postfix))]
internal static class Patch_IsoRimSunShadowsSkipLiftStructure
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    private static readonly FieldInfo SectionField = AccessTools.Field(typeof(SectionLayer), "section");

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        MethodInfo suppress = AccessTools.Method(typeof(Patch_IsoRimSunShadowsSkipLiftStructure), nameof(NullIfInFlight));
        int injected = 0;
        for (int i = codes.Count - 1; i >= 1; i--)
        {
            if (codes[i].opcode == OpCodes.Ldelem_Ref && codes[i - 1].operand is MethodInfo indexer &&
                indexer.DeclaringType == typeof(CellIndices) && indexer.Name == nameof(CellIndices.CellToIndex))
            {
                codes.Insert(i + 1, new CodeInstruction(OpCodes.Call, suppress));
                injected++;
            }
        }

        if (injected == 0)
        {
            Fallback.MarkMissing();
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_SunShadowInjectionSite", ULS_IsoRimLocate.Site("Patches.SunShadowsRegenerate_Postfix", ULS_LogText.Fragment("ULS_Log_Frag_IsoRim_SunShadowInjectionSite")));
        }

        return codes;
    }

    internal static Building NullIfInFlight(Building building)
    {
        return Fallback.Missing ? building : ULS_SunShadowSkip.NullIfInFlight(building);
    }

    private static void Prefix(SectionLayer __0, out int __state)
    {
        __state = -1;
        if (!Fallback.Missing || __0 == null || !IsoRim.View3D.Active)
        {
            return;
        }

        LayerSubMesh subMesh = __0.GetSubMesh(MatBases.SunShadow);
        if (subMesh.verts.Count > 0)
        {
            __state = subMesh.tris.Count / 3;
        }
    }

    private static void Postfix(SectionLayer __0, int __state)
    {
        if (__state < 0 || SectionField.GetValue(__0) is not Section { map: { } map } section)
        {
            return;
        }

        LayerSubMesh subMesh = __0.GetSubMesh(MatBases.SunShadow);
        int changed = ULS_SunShadowSkip.CullInFlight(subMesh, map, fromTri: __state);
        int added = AddStripsBelowInFlight(subMesh, section, map);
        if (added > 0)
        {
            subMesh.finalized = false;
            subMesh.FinalizeMesh(MeshParts.Verts | MeshParts.Tris | MeshParts.Colors);
            subMesh.mesh.bounds = new Bounds(Vector3.zero, new Vector3(1000f, 1000f, 1000f));
        }

        Fallback.RecordSuppressed(changed + added);
    }

    private static int AddStripsBelowInFlight(LayerSubMesh subMesh, Section section, Map map)
    {
        float y = AltitudeLayer.Shadows.AltitudeFor();
        Color32 low = new Color32(0, 0, 0, 0);
        int maxX = Math.Min(section.botLeft.x + 17, map.Size.x);
        int maxZ = Math.Min(section.botLeft.z + 17, map.Size.z - 1);
        int added = 0;
        for (int i = section.botLeft.x; i < maxX; i++)
        {
            for (int j = section.botLeft.z; j < maxZ; j++)
            {
                Building building = map.edificeGrid[new IntVec3(i, 0, j)];
                if (building == null || !(building.def.staticSunShadowHeight > 0f) ||
                    ULS_SunShadowSkip.NullIfInFlight(building) == null)
                {
                    continue;
                }

                Building north = map.edificeGrid[new IntVec3(i, 0, j + 1)];
                float height = building.def.staticSunShadowHeight;
                if (north == null || ULS_SunShadowSkip.NullIfInFlight(north) != null ||
                    north.def.staticSunShadowHeight < height)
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
                added++;
            }
        }

        return added;
    }
}
