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

    RaiseOutAtRecord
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

        if (disposition == ULS_LoweredDisposition.RaiseOutAtRecord &&
            !LandingBlocked(map, thing.def, anchor, rotation, ignoreLooseItems))
        {
            ULS_StructureTransit.RaiseOut(thing, record, anchor, map, rotation, WipeMode.VanishOrMoveAside);
            return true;
        }

        DestroyUnspawnedRefunded(thing, map, anchor, rotation);
        return true;
    }

    internal static bool LandingBlocked(Map map, ThingDef lowered, IntVec3 anchor, Rot4 rotation,
        bool ignoreLooseItems = false)
    {
        return ULS_LandingConflict.AnyHitIn(map, GenAdj.OccupiedRect(anchor, rotation, lowered.size), lowered, false,
            ignoreLooseItems);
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
        ULS_Utility.DestroyForced(building, DestroyMode.Vanish);
    }

    internal static void DestroyUnspawnedKilled(Thing building, Map map, IntVec3 cell, Rot4 rotation,
        List<Thing> leavingsOut)
    {
        building.Position = cell;
        building.Rotation = rotation;
        EjectHeldThings(building, map, cell);
        GenLeaving.DoLeavingsFor(building, map, DestroyMode.KillFinalize, leavingsOut);
        ULS_Utility.DestroyForced(building, DestroyMode.KillFinalize);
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
