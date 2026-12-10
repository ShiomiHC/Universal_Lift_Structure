namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Graphic_Linked), nameof(Graphic_Linked.Print))]
internal static class Patch_ControllerBlueprintPrint
{
    private static bool Prefix(Graphic_Linked __instance, SectionLayer layer, Thing thing)
    {
        if (thing is not Blueprint blueprint ||
            !Building_LiftController.IsControllerDef(blueprint.def.entityDefToBuild as ThingDef))
        {
            return true;
        }

        ULS_ControllerFrame.PrintBlueprint(layer, blueprint, __instance);
        if (__instance.ShadowGraphic != null)
        {
            __instance.ShadowGraphic.Print(layer, thing, 0f);
        }

        return false;
    }
}
