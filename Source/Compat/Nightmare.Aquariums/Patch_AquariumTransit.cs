using Adjacent = Universal_Lift_Structure.Compat.WithAquariums.ULS_AquariumTransit.Adjacent;
using Aquariums;
using HarmonyLib;
using Verse;

namespace Universal_Lift_Structure.Compat.WithAquariums;

[HarmonyPatch(typeof(ThingComp_FishTank), nameof(ThingComp_FishTank.PostDeSpawn))]
internal static class Patch_AquariumLower
{
    private static void Prefix(ThingComp_FishTank __instance, Map map, ref DestroyMode mode, out TankNet __state)
    {
        __state = null;
        if (ULS_StructureTransit.LoweringIn == __instance.parent)
        {
            __state = __instance.ConnectedNet;
            ULS_AquariumTransit.Lower(__instance, map);
            mode = DestroyMode.WillReplace;
        }
    }

    private static void Postfix(ThingComp_FishTank __instance, Map map, TankNet __state)
    {
        if (__state != null)
        {
            ULS_AquariumTransit.RemoveDuplicates(__state, ULS_AquariumTransit.Neighbors(map, __instance.parent.Position));
        }
    }
}

[HarmonyPatch(typeof(ThingComp_TankNetUnit), nameof(ThingComp_TankNetUnit.PostDeSpawn))]
internal static class Patch_AquariumExit
{
    private static void Postfix(ThingComp_TankNetUnit __instance, Map map)
    {
        if (ULS_StructureTransit.LoweringIn == __instance.parent &&
            (__instance is ThingComp_FishTank || ULS_AquariumTransit.InsideTank(__instance.parent)))
        {
            ULS_AquariumTransit.AfterExit(__instance, map);
        }
    }
}

[HarmonyPatch(typeof(ThingComp_TankNetUnit), nameof(ThingComp_TankNetUnit.PostExposeData))]
internal static class Patch_AquariumSave
{
    private static void Postfix(ThingComp_TankNetUnit __instance) => ULS_AquariumTransit.Expose(__instance);
}

[HarmonyPatch(typeof(ThingComp_TankNetUnit), nameof(ThingComp_TankNetUnit.PostSpawnSetup))]
internal static class Patch_AquariumReturn
{
    private static void Prefix(ThingComp_TankNetUnit __instance, bool respawningAfterLoad, out Adjacent __state)
    {
        __state = default;
        if (!respawningAfterLoad && __instance is ThingComp_FishTank && ULS_AquariumTransit.IsDetached(__instance))
        {
            ThingWithComps tank = __instance.parent;
            __state = ULS_AquariumTransit.Neighbors(tank.Map, tank.Position);
        }
    }

    private static void Postfix(ThingComp_TankNetUnit __instance, bool respawningAfterLoad, Adjacent __state)
    {
        if (!respawningAfterLoad)
        {
            ULS_AquariumTransit.Raise(__instance, __state);
        }
    }
}

[HarmonyPatch(typeof(ThingComp_AutoHaulFishTank), nameof(ThingComp_AutoHaulFishTank.Notify_Filled))]
internal static class Patch_AquariumFilled
{
    private static bool Prefix() => ULS_AquariumTransit.Transferring == null;
}

[HarmonyPatch(typeof(ThingComp_AutoHaulFishTank), nameof(ThingComp_AutoHaulFishTank.Notify_Emptied))]
internal static class Patch_AquariumEmptied
{
    private static bool Prefix() => ULS_AquariumTransit.Transferring == null;
}
