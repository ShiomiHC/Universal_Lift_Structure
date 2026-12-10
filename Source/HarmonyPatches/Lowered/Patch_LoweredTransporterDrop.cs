using System.Reflection;

namespace Universal_Lift_Structure;

[HarmonyPatch]
internal static class Patch_LoweredTransporterDrop
{
    [HarmonyTargetMethod]
    private static MethodBase TargetMethod()
    {
        return AccessTools.Method(typeof(ThingOwner), nameof(ThingOwner.TryDrop), new[]
        {
            typeof(Thing), typeof(ThingPlaceMode), typeof(Thing).MakeByRefType(),
            typeof(Action<Thing, int>), typeof(Predicate<IntVec3>)
        });
    }

    [HarmonyPrefix]
    private static bool Prefix(ThingOwner __instance, ref Thing lastResultingThing, ref bool __result)
    {
        if (__instance.Owner is not CompTransporter transporter ||
            !ULS_LoweredSubtree.TryGetHost(transporter.parent, out _))
        {
            return true;
        }

        lastResultingThing = null;
        __result = false;
        return false;
    }
}

[HarmonyPatch]
internal static class Patch_LoweredTransporterDropCount
{
    [HarmonyTargetMethod]
    private static MethodBase TargetMethod()
    {
        return AccessTools.Method(typeof(ThingOwner), nameof(ThingOwner.TryDrop), new[]
        {
            typeof(Thing), typeof(ThingPlaceMode), typeof(int), typeof(Thing).MakeByRefType(),
            typeof(Action<Thing, int>), typeof(Predicate<IntVec3>)
        });
    }

    [HarmonyPrefix]
    private static bool Prefix(ThingOwner __instance, ref Thing lastResultingThing, ref bool __result)
    {
        if (__instance.Owner is not CompTransporter transporter ||
            !ULS_LoweredSubtree.TryGetHost(transporter.parent, out _))
        {
            return true;
        }

        lastResultingThing = null;
        __result = false;
        return false;
    }
}
