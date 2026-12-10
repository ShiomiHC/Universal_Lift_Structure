namespace Universal_Lift_Structure;

internal static class ULS_LoweredNewThings
{
    internal static bool PutIn(Thing item, Thing_ULS_ControllerContainer container, IntVec3 anchor, Map map,
        out ULS_LoweredRecord record)
    {
        record = null;
        if (map == null || !ULS_Utility.TryGetControllerAt(map, anchor, out Building_LiftController controller))
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_LoweredNewThing_NoController", anchor, item.LabelCap);
            return false;
        }

        return controller.LowerInThing(item, container, anchor, out record);
    }

    internal static bool TryGetContainer(Thing thing, out Thing_ULS_ControllerContainer container)
    {
        container = ULS_LoweredSubtree.TryGetHost(thing, out Thing host) ? host as Thing_ULS_ControllerContainer : null;
        return container != null;
    }
}

internal static class ULS_LoweredSpawnRedirect
{
    [ULS_ScratchBuffer]
    private static Thing_ULS_ControllerContainer container;

    private static IntVec3 anchor;

    [ULS_ScratchBuffer]
    private static Map map;

    internal readonly struct Scope
    {
        private readonly Thing_ULS_ControllerContainer.HoldOpenScope holdOpen;
        private readonly bool active;

        internal Scope(Thing_ULS_ControllerContainer.HoldOpenScope holdOpen)
        {
            this.holdOpen = holdOpen;
            active = true;
        }

        internal void End()
        {
            if (!active)
            {
                return;
            }

            container = null;
            map = null;
            holdOpen.Dispose();
        }
    }

    internal static Scope Begin(Thing_ULS_ControllerContainer target, IntVec3 cell, Map targetMap)
    {
        container = target;
        anchor = cell;
        map = targetMap;
        return new Scope(target.HoldOpen());
    }

    internal static Thing Spawn(Thing newThing, IntVec3 loc, Map spawnMap, WipeMode wipeMode)
    {
        if (container == null)
        {
            return GenSpawn.Spawn(newThing, loc, spawnMap, wipeMode);
        }

        Thing_ULS_ControllerContainer target = container;
        container = null;
        if (ULS_LoweredNewThings.PutIn(newThing, target, anchor, map, out ULS_LoweredRecord record))
        {
            record.entityBreakout = true;
        }

        return newThing;
    }
}

internal static class ULS_LoweredPlaceRedirect
{
    [ULS_ScratchBuffer]
    private static Thing_ULS_ControllerContainer container;

    private static IntVec3 anchor;

    [ULS_ScratchBuffer]
    private static Map map;

    internal readonly struct Scope
    {
        private readonly Thing_ULS_ControllerContainer.HoldOpenScope holdOpen;
        private readonly bool active;

        internal Scope(Thing_ULS_ControllerContainer.HoldOpenScope holdOpen)
        {
            this.holdOpen = holdOpen;
            active = true;
        }

        internal void End()
        {
            if (!active)
            {
                return;
            }

            container = null;
            map = null;
            holdOpen.Dispose();
        }
    }

    internal static Scope Begin(Thing_ULS_ControllerContainer target, IntVec3 cell, Map targetMap)
    {
        container = target;
        anchor = cell;
        map = targetMap;
        return new Scope(target.HoldOpen());
    }

    internal static bool Place(Thing thing, IntVec3 center, Map placeMap, ThingPlaceMode mode,
        Action<Thing, int> placedAction, Predicate<IntVec3> nearPlaceValidator, Rot4? rot, int squareRadius)
    {
        if (container == null)
        {
            return GenPlace.TryPlaceThing(thing, center, placeMap, mode, placedAction, nearPlaceValidator, rot, squareRadius);
        }

        return ULS_LoweredNewThings.PutIn(thing, container, anchor, map, out _);
    }
}
