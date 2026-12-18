namespace Universal_Lift_Structure;

internal static class ULS_LoweredNewThings
{
    internal static bool PutIn(Thing item, Thing_ULS_ControllerContainer container, IntVec3 anchor, Map map, int stowedTray,
        out ULS_LoweredRecord record)
    {
        record = null;
        if (map == null || !ULS_Utility.TryGetControllerAt(map, anchor, out Building_LiftController controller))
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_LoweredNewThing_NoController", anchor, item.LabelCap);
            return false;
        }

        return controller.LowerInThing(item, container, anchor, out record, stowedTray: stowedTray);
    }

    internal static int StowedTrayOf(Thing source)
    {
        if (source is Pawn pawn && ULS_LoweredDeathScope.TryGet(pawn, out Thing_ULS_ControllerContainer dyingIn) &&
            dyingIn.AwaitingCorpseRecordOf(pawn) is { } awaiting)
        {
            return awaiting.stowedTray;
        }

        Thing current = source;
        IThingHolder holder = source?.ParentHolder;
        while (holder != null)
        {
            if (holder is Thing_ULS_ControllerContainer container)
            {
                if (container.RecordOf(current) is { } record)
                {
                    return record.stowedTray;
                }

                break;
            }

            if (holder is ULS_LegacyControllerHolder or IULS_LoweredRecordHost)
            {
                return -1;
            }

            if (holder is Thing thing)
            {
                current = thing;
            }

            holder = holder.ParentHolder;
        }

        ULS_LogText.Report("ULS_Log_Error_Gameplay_LoweredNewThing_SourceRecordMissing", source?.LabelCap);
        return -1;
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

    private static int stowedTray = -1;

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

    internal static Scope Begin(Thing_ULS_ControllerContainer target, IntVec3 cell, Map targetMap, Thing source)
    {
        container = target;
        anchor = cell;
        map = targetMap;
        stowedTray = ULS_LoweredNewThings.StowedTrayOf(source);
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
        if (ULS_LoweredNewThings.PutIn(newThing, target, anchor, map, stowedTray, out ULS_LoweredRecord record))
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

    private static int stowedTray = -1;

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

    internal static Scope Begin(Thing_ULS_ControllerContainer target, IntVec3 cell, Map targetMap, Thing source)
    {
        container = target;
        anchor = cell;
        map = targetMap;
        stowedTray = ULS_LoweredNewThings.StowedTrayOf(source);
        return new Scope(target.HoldOpen());
    }

    internal static bool Place(Thing thing, IntVec3 center, Map placeMap, ThingPlaceMode mode,
        Action<Thing, int> placedAction, Predicate<IntVec3> nearPlaceValidator, Rot4? rot, int squareRadius)
    {
        if (container == null)
        {
            return GenPlace.TryPlaceThing(thing, center, placeMap, mode, placedAction, nearPlaceValidator, rot, squareRadius);
        }

        return ULS_LoweredNewThings.PutIn(thing, container, anchor, map, stowedTray, out _);
    }
}
