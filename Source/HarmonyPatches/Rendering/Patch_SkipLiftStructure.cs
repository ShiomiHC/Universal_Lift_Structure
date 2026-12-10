namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(SectionLayer_ThingsGeneral), "TakePrintFrom")]
internal static class Patch_SectionLayer_ThingsGeneral_SkipLiftStructure
{
    public static bool Prefix(SectionLayer_ThingsGeneral __instance, Thing t)
    {
        if (__instance is SectionLayer_ULS_HeldThings || ULS_PlatformContentDraw.IsCaptureLayer(__instance) ||
            ULS_PrintDraft.IsPrinting(__instance))
        {
            return true;
        }

        if (ULS_DrawSuppression.TryGetPlatformContentRun(t, out ULS_GroupLiftRun run) ||
            ULS_DrawSuppression.TryGetPillarRiderRun(t, out run))
        {
            ULS_PlatformContentDraw.CapturePrint(t, run);
            return false;
        }

        return !ULS_DrawSuppression.Held(t) && !ULS_DrawSuppression.InFlight(t);
    }
}

[HarmonyPatch(typeof(Thing), nameof(Thing.Destroy))]
internal static class Patch_Thing_Destroy_RetirePlatformCapture
{
    internal readonly struct DestroyState
    {
        internal readonly Map map;
        internal readonly ULS_LoweredRecord record;

        internal DestroyState(Map map, ULS_LoweredRecord record)
        {
            this.map = map;
            this.record = record;
        }
    }

    public static void Prefix(Thing __instance, out DestroyState __state)
    {
        ULS_LoweredRecord record = __instance.ParentHolder is Thing_ULS_ControllerContainer container
            ? container.RecordOf(__instance)
            : null;
        __state = new DestroyState(__instance.MapHeld, record);
    }

    public static void Postfix(Thing __instance, DestroyState __state)
    {
        if (__instance.Destroyed)
        {
            ULS_PlatformContentDraw.ForgetThing(__instance, __state.map, __state.record);
        }
    }
}

[HarmonyPatch(typeof(Thing), nameof(Thing.DynamicDrawPhase))]
internal static class Patch_Thing_DynamicDrawPhase_SkipLiftStructure
{
    public static bool Prefix(Thing __instance, DrawPhase phase, out ULS_PlatformPawnDraw.ScopeToken __state)
    {
        __state = default;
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

    private static void Finalizer(ULS_PlatformPawnDraw.ScopeToken __state)
    {
        ULS_PlatformPawnDraw.Pop(__state);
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
