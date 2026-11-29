namespace Universal_Lift_Structure;

[HarmonyPatch("Verse.SectionLayer_EdgeShadows", "Regenerate")]
internal static class Patch_SectionLayer_EdgeShadows_HoleLiftFootprint
{
    private static readonly System.Reflection.FieldInfo SectionField =
        AccessTools.Field(typeof(SectionLayer), "section");

    private static void Postfix(object __instance)
    {
        if (__instance is not SectionLayer layer ||
            SectionField?.GetValue(__instance) is not Section section ||
            section.map == null)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = section.map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null || groupComp.GetInFlightFootprintView().Count == 0)
        {
            return;
        }

        LayerSubMesh sm = layer.GetSubMesh(MatBases.EdgeShadow);
        List<int> tris = sm.tris;
        List<Vector3> verts = sm.verts;
        int write = 0;
        for (int read = 0; read + 2 < tris.Count; read += 3)
        {
            Vector3 a = verts[tris[read]];
            Vector3 b = verts[tris[read + 1]];
            Vector3 c = verts[tris[read + 2]];

            if (groupComp.IsEdgeShadowHole(((a + b + c) / 3f).ToIntVec3()))
            {
                continue;
            }

            tris[write++] = tris[read];
            tris[write++] = tris[read + 1];
            tris[write++] = tris[read + 2];
        }

        if (write == tris.Count)
        {
            return;
        }

        tris.RemoveRange(write, tris.Count - write);

        sm.finalized = false;
        if (tris.Count == 0)
        {
#pragma warning disable RS0030
            sm.mesh.Clear();
#pragma warning restore RS0030
            return;
        }

        sm.FinalizeMesh(MeshParts.Verts | MeshParts.Tris | MeshParts.Colors);
    }
}

[ULS_PresentationPatch(staticAppearance: true)]
[HarmonyPatch("Verse.SectionLayer_EdgeShadows", "Regenerate")]
internal static class Patch_SectionLayer_EdgeShadows_SkipLiftCasters
{
    private const int ExpectedSites = 3;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        List<int> sites = Enumerable.Range(0, codes.Count)
            .Where(i => codes[i].opcode == System.Reflection.Emit.OpCodes.Ldelem_Ref).ToList();
        if (sites.Count != ExpectedSites)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_EdgeShadows_ReadSites", ULS_LogLocate.VanillaSite("SectionLayer_EdgeShadows.Regenerate", ULS_LogText.Fragment("ULS_Log_Frag_EdgeShadows_ReadSite")));
            return codes;
        }

        System.Reflection.MethodInfo filter =
            AccessTools.Method(typeof(Patch_SectionLayer_EdgeShadows_SkipLiftCasters), nameof(NullIfLifting));
        for (int i = sites.Count - 1; i >= 0; i--)
        {
            codes.Insert(sites[i] + 1, new CodeInstruction(System.Reflection.Emit.OpCodes.Call, filter));
        }

        return codes;
    }

    internal static Building NullIfLifting(Building building)
    {
        if (building?.def == null || !building.def.castEdgeShadows ||
            !ULS_MapComps.TryGet(building.Map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            return building;
        }

        return groupComp.IsEdgeShadowHole(building.Position) ? null : building;
    }
}
