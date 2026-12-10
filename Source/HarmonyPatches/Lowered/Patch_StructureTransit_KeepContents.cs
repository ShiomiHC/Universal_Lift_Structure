namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(ThingOwner), nameof(ThingOwner.TryDropAll))]
internal static class Patch_StructureTransit_KeepContents
{
    [HarmonyPrefix]
    private static bool Prefix(ThingOwner __instance, ref bool __result)
    {
        Thing storing = ULS_StructureTransit.LoweringIn;
        if (storing == null)
        {
            return true;
        }

        if (ReferenceEquals(__instance.Owner, storing) ||
            (__instance.Owner is ThingComp comp && ReferenceEquals(comp.parent, storing)))
        {
            __result = true;
            return false;
        }

        return true;
    }
}
