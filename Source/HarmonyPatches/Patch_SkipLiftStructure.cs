namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(SectionLayer_ThingsGeneral), "TakePrintFrom")]
internal static class Patch_SectionLayer_ThingsGeneral_SkipLiftStructure
{
    public static bool Prefix(SectionLayer_ThingsGeneral __instance, Thing t)
    {
        if (ULS_PlatformContentDraw.IsCaptureLayer(__instance))
        {
            return true;
        }

        if (ULS_DrawSuppression.PlatformContentInFlight(t) || ULS_DrawSuppression.PillarRider(t))
        {
            ULS_PlatformContentDraw.CapturePrint(t);
            return false;
        }

        return !ULS_DrawSuppression.InFlight(t);
    }
}

[HarmonyPatch(typeof(Thing), nameof(Thing.Destroy))]
internal static class Patch_Thing_Destroy_RetirePlatformCapture
{
    public static void Postfix(Thing __instance)
    {
        if (__instance.Destroyed)
        {
            ULS_PlatformContentDraw.ForgetThing(__instance);
        }
    }
}

[HarmonyPatch(typeof(Thing), nameof(Thing.DynamicDrawPhase))]
internal static class Patch_Thing_DynamicDrawPhase_SkipLiftStructure
{
    public static bool Prefix(Thing __instance, DrawPhase phase, out bool __state)
    {
        __state = false;
        if (phase != DrawPhase.Draw)
        {
            return true;
        }

        if (!ULS_DrawSuppression.TryGetPlatformContentRun(__instance, out ULS_GroupLiftRun run))
        {
            return !ULS_DrawSuppression.InFlight(__instance);
        }

        if (!ULS_PlatformContentDraw.DrawsDynamicOnMap(__instance))
        {
            return false;
        }

        __state = ULS_PlatformContentDraw.PushMapSideScope(__instance, run);
        return true;
    }

    private static void Finalizer(bool __state)
    {
        if (__state)
        {
            ULS_PlatformPawnDraw.Pop();
        }
    }
}

[HarmonyPatch(typeof(SectionLayer_BuildingsDamage), "PrintDamageVisualsFrom")]
internal static class Patch_SectionLayer_BuildingsDamage_SkipLiftStructure
{
    public static bool Prefix(Building b)
    {
        return !ULS_DrawSuppression.InFlight(b) && !ULS_DrawSuppression.PillarRider(b);
    }
}

[HarmonyPatch(typeof(SectionLayer_ThingsPowerGrid), "TakePrintFrom")]
internal static class Patch_SectionLayer_ThingsPowerGrid_SkipLiftStructure
{
    public static bool Prefix(Thing t)
    {
        return !ULS_DrawSuppression.InFlight(t) && !ULS_DrawSuppression.PillarRider(t);
    }
}
