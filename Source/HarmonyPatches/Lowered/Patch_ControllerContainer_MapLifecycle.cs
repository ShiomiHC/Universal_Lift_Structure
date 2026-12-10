using RimWorld.Planet;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(MapParent), nameof(MapParent.Destroy))]
internal static class Patch_ControllerContainer_MapLifecycle
{
    [HarmonyPrefix]
    private static void Prefix(MapParent __instance)
    {
        if (ULS_ControllerContainerMapComponent.For(__instance.Map) is not { } component)
        {
            return;
        }

        List<Thing> lowered = new List<Thing>();
        IReadOnlyList<Thing_ULS_ControllerContainer> containers = component.AllContainers;
        for (int i = 0; i < containers.Count; i++)
        {
            lowered.AddRange(containers[i].GetDirectlyHeldThings());
        }

        for (int i = lowered.Count - 1; i >= 0; i--)
        {
            lowered[i].Notify_LeftBehind();
        }
    }
}
