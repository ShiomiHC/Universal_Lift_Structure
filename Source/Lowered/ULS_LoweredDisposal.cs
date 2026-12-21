namespace Universal_Lift_Structure;

internal enum ULS_HostLeaveMode
{
    Collapse,
    Deconstruct,
    Vanish
}

internal enum ULS_LoweredDisposition
{
    RefundInPlace,

    RaiseOutAtRecord,

    MinifyOrRefund
}

internal static class ULS_LoweredDisposal
{
    internal static bool DisposeThing(Thing thing, ULS_LoweredRecord record, Map map, IntVec3 anchor,
        Rot4 rotation, ULS_LoweredDisposition disposition, bool ignoreLooseItems = false)
    {
        if (!ULS_LoweredContents.IsStructure(thing))
        {
            return ULS_StructureTransit.RaiseOutLoose(thing, record, anchor, map);
        }

        if (disposition == ULS_LoweredDisposition.MinifyOrRefund && thing.def.Minifiable)
        {
            ULS_StructureTransit.RaiseOutMinified(thing, record, anchor, map);
            return true;
        }

        if (disposition == ULS_LoweredDisposition.RaiseOutAtRecord &&
            !LandingBlocked(map, thing, anchor, rotation, ignoreLooseItems))
        {
            ULS_StructureTransit.RaiseOut(thing, record, anchor, map, rotation, WipeMode.VanishOrMoveAside);
            return true;
        }

        DestroyUnspawnedRefunded(thing, map, anchor, rotation);
        return true;
    }

    internal static bool LandingBlocked(Map map, Thing lowered, IntVec3 anchor, Rot4 rotation,
        bool ignoreLooseItems = false)
    {
        return ULS_LandingConflict.AnyHitIn(map, ULS_LoweredPlacement.FootprintAt(lowered, anchor, rotation), lowered.def,
            false, ignoreLooseItems);
    }

    internal static void DestroyUnspawnedRefunded(Thing building, Map map, IntVec3 cell, Rot4 rotation)
    {
        if (Current.ProgramState != ProgramState.Playing)
        {
            LongEventHandler.ExecuteWhenFinished(() => DestroyUnspawnedRefundedNow(building, map, cell, rotation));
            return;
        }

        DestroyUnspawnedRefundedNow(building, map, cell, rotation);
    }

    private static void DestroyUnspawnedRefundedNow(Thing building, Map map, IntVec3 cell, Rot4 rotation)
    {
        building.Position = cell;
        building.Rotation = rotation;
        EjectHeldThings(building, map, cell);
        GenLeaving.DoLeavingsFor(building, map, DestroyMode.Deconstruct);
        DestroyLowered(building, map, DestroyMode.Vanish, forced: true);
    }

    internal static void DestroyUnspawnedKilled(Thing building, Map map, IntVec3 cell, Rot4 rotation,
        List<Thing> leavingsOut)
    {
        building.Position = cell;
        building.Rotation = rotation;
        EjectHeldThings(building, map, cell);
        GenLeaving.DoLeavingsFor(building, map, DestroyMode.KillFinalize, leavingsOut);
        DestroyLowered(building, map, DestroyMode.KillFinalize, forced: true);
    }

    internal static void DestroyLowered(Thing thing, Map map, DestroyMode mode = DestroyMode.Vanish, bool forced = false)
    {
        Thing previousThing = s_DestroyingThing;
        Map previousMap = s_DestroyingMap;
        s_DestroyingThing = thing;
        s_DestroyingMap = map;
        try
        {
            if (forced)
            {
                ULS_Utility.DestroyForced(thing, mode);
            }
            else
            {
                thing.Destroy(mode);
            }
        }
        catch (Exception e)
        {
            ULS_LogText.Report(thing.Destroyed
                    ? "ULS_Log_Error_Gameplay_LoweredDisposal_DestroyCallbackThrew"
                    : "ULS_Log_Error_Loss_LoweredDisposal_DestroyThrew",
                thing.LabelCap, e);
        }
        finally
        {
            s_DestroyingThing = previousThing;
            s_DestroyingMap = previousMap;
        }
    }

    [ULS_ScratchBuffer]
    private static Thing s_DestroyingThing;
    [ULS_ScratchBuffer]
    private static Map s_DestroyingMap;

    internal static Map MapHeldForDestroy(Thing thing) =>
        ReferenceEquals(thing, s_DestroyingThing) ? s_DestroyingMap : thing.MapHeld;

    private static Action<Building, DestroyMode> s_BuildingDestroy;

    internal static bool TryDestroyUnspawnedQuestHive(Hive hive, DestroyMode mode)
    {
        if (hive != s_DestroyingThing || hive.Spawned || hive.questTags.NullOrEmpty())
        {
            return false;
        }

        bool anyOtherAwake = false;
        List<Thing> hives = s_DestroyingMap.listerThings.ThingsOfDef(hive.def);
        for (int i = 0; i < hives.Count; i++)
        {
            if (hives[i] is Hive other && other != hive && other.CompDormant.Awake && !other.questTags.NullOrEmpty() &&
                QuestUtility.AnyMatchingTags(other.questTags, hive.questTags))
            {
                anyOtherAwake = true;
                break;
            }
        }

        if (!anyOtherAwake)
        {
            QuestUtility.SendQuestTargetSignals(hive.questTags, "AllHivesDestroyed");
        }

        s_BuildingDestroy ??= AccessTools.MethodDelegate<Action<Building, DestroyMode>>(
            AccessTools.Method(typeof(Building), nameof(Building.Destroy)), virtualCall: false);
        s_BuildingDestroy(hive, mode);
        return true;
    }

    internal static void EjectHeldThings(Thing building, Map map, IntVec3 cell)
    {
        if (building is IThingHolder holder)
        {
            DropHeld(holder.GetDirectlyHeldThings(), building, map, cell);
        }

        if (building is ThingWithComps withComps)
        {
            List<ThingComp> comps = withComps.AllComps;
            for (int i = 0; i < comps.Count; i++)
            {
                if (comps[i] is IThingHolder compHolder)
                {
                    DropHeld(compHolder.GetDirectlyHeldThings(), building, map, cell);
                }
            }
        }
    }

    internal static void DropHeld(ThingOwner owner, Thing building, Map map, IntVec3 cell)
    {
        if (owner == null || owner.Count == 0)
        {
            return;
        }

        if (!owner.TryDropAll(cell, map, ThingPlaceMode.Near))
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_LoweredDisposal_MissingContentSpace", building.LabelCap, cell,
                string.Join(ULS_LogText.Format("ULS_Log_Frag_LoweredDisposal_LabelSeparator"),
                    owner.Select(thing => thing.LabelCap.ToString())));
        }
    }
}
