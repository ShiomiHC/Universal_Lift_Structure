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
    public static bool Prefix(SectionLayer_BuildingsDamage __instance, Building b, out ULS_CrackPrinting.StaticPrint __state)
    {
        __state = default;
        if (ULS_CrackPrinting.IsDraft(__instance) ||
            !ULS_MapComps.TryGet(b.Map, out ULS_ControllerGroupMapComponent groups, out _) ||
            !groups.LiftRuns.HasAnyLiftRun)
        {
            return true;
        }

        if (ULS_DrawSuppression.PillarRider(b))
        {
            return false;
        }

        bool stationary = !ULS_DrawSuppression.InFlight(b);
        if (ULS_DrawCompatHooks.StaticView3DActive?.Invoke() == true)
        {
            return stationary;
        }

        var owners = ULS_CrackPrinting.OwnersFor(b.Map, b, b.Position);
        bool east = owners.east == null ? stationary : ULS_CrackPrinting.Stationary(owners.east);
        bool north = owners.north == null ? stationary : ULS_CrackPrinting.Stationary(owners.north);
        if (stationary == east && stationary == north)
        {
            return stationary;
        }

        __state = new(__instance, owners, stationary, east, north);
        return true;
    }

    public static void Postfix(SectionLayer_BuildingsDamage __instance, Building b, ULS_CrackPrinting.StaticPrint __state)
    {
        __state.Apply(__instance, b.Position);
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
