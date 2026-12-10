namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(RestUtility), nameof(RestUtility.CurrentBed), [typeof(Pawn), typeof(int?)],
    [ArgumentType.Normal, ArgumentType.Out])]
internal static class Patch_LoweredCurrentBed
{
    private static bool Prefix(Pawn p, ref int? sleepingSlot, ref Building_Bed __result)
    {
        if (!ULS_LoweredRest.TryScopedBed(p, out Building_Bed bed))
        {
            return true;
        }

        sleepingSlot = 0;
        for (int i = 0; i < bed.SleepingSlotsCount; i++)
        {
            if (bed.GetSleepingSlotPos(i) == p.Position)
            {
                sleepingSlot = i;
                break;
            }
        }

        __result = bed;
        return false;
    }
}

[HarmonyPatch(typeof(PawnUtility), nameof(PawnUtility.GainComfortFromThingIfPossible))]
internal static class Patch_LoweredBedComfort
{
    private static void Prefix(Pawn p, ref Thing from)
    {
        if (ULS_LoweredRest.TryScopedBed(p, out Building_Bed bed))
        {
            from = bed;
        }
    }
}

[HarmonyPatch(typeof(Need_MechEnergy), nameof(Need_MechEnergy.IsSelfShutdown), MethodType.Getter)]
internal static class Patch_LoweredSelfShutdown
{
    private static void Postfix(Pawn ___pawn, ref bool __result)
    {
        __result = __result || ULS_LoweredRest.RecordOf(___pawn) is { selfShutdown: true };
    }
}

[HarmonyPatch(typeof(Need_MechEnergy), nameof(Need_MechEnergy.FallPerDay), MethodType.Getter)]
internal static class Patch_LoweredMechChargeFall
{
    private static void Postfix(Pawn ___pawn, ref float __result)
    {
        if (__result > 0f && ULS_LoweredRest.RecordOf(___pawn) is { mechCharger: not null } record &&
            ULS_LoweredRest.ChargingAt(___pawn, record) != null)
        {
            __result = 0f;
        }
    }
}

[HarmonyPatch(typeof(Gene_Deathrest), nameof(Gene_Deathrest.DeathrestEfficiency), MethodType.Getter)]
internal static class Patch_LoweredDeathrestEfficiency
{
    private static float Postfix(float efficiency, Gene_Deathrest __instance)
    {
        Pawn pawn = __instance.pawn;
        if (ULS_LoweredRest.TryScopedBed(pawn, out _) ||
            ULS_LoweredRest.RecordOf(pawn) is not { bed: not null } record)
        {
            return efficiency;
        }

        using (new ULS_LoweredRest.BedScope(pawn, record))
        {
            return ULS_LoweredRest.TryScopedBed(pawn, out _) ? __instance.DeathrestEfficiency : efficiency;
        }
    }
}

[HarmonyPatch(typeof(Gene_Deathrest), "CanUseBindableNow")]
internal static class Patch_LoweredDeathrestBindable
{
    private static void Postfix(Gene_Deathrest __instance, Thing building, ref bool __result)
    {
        __result = __result || ULS_LoweredRest.RecordOf(__instance.pawn) is { bed: not null } &&
            __instance.BoundBuildings.Contains(building) &&
            (building.Spawned || building.ParentHolder is Thing_ULS_ControllerContainer);
    }
}

[HarmonyPatch(typeof(CompDeathrestBindable), nameof(CompDeathrestBindable.CanIncreasePresence), MethodType.Getter)]
internal static class Patch_LoweredDeathrestDevice
{
    private static void Postfix(CompDeathrestBindable __instance, ref bool __result)
    {
        ThingWithComps parent = __instance.parent;
        if (parent.ParentHolder is not Thing_ULS_ControllerContainer || __instance.BoundPawn is not { } pawn)
        {
            return;
        }

        Building_Bed bed = pawn.CurrentBed();
        __result = parent.GetComp<CompRefuelable>() is not { HasFuel: false } &&
                   (parent.GetComp<CompPowerTrader>() == null || ULS_LoweredRest.Supplied(parent)) && bed != null &&
                   (bed == parent || bed.TryGetComp<CompDeathrestBindable>()?.BoundPawn == pawn);
    }
}

[HarmonyPatch(typeof(CompDeathrestBindable), nameof(CompDeathrestBindable.TryIncreasePresence))]
internal static class Patch_LoweredDeathrestFuel
{
    private static void Postfix(CompDeathrestBindable __instance, int delta)
    {
        ThingWithComps parent = __instance.parent;
        if (parent.ParentHolder is not Thing_ULS_ControllerContainer || !__instance.CanIncreasePresence ||
            parent.GetComp<CompRefuelable>() is not { Props.consumeFuelOnlyWhenUsed: true } fuel)
        {
            return;
        }

        for (int i = 0; i < delta; i++)
        {
            fuel.Notify_UsedThisTick();
        }
    }
}
