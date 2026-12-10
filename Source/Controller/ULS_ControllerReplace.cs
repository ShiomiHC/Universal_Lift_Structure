namespace Universal_Lift_Structure;

internal static class ULS_ControllerReplace
{
    internal const string InLiftKey = "ULS_Place_Replace_Lifting";
    internal const string LinkedRangeKey = "ULS_Place_Replace_LinkedRange";

    [ULS_ScratchBuffer]
    internal static Building_LiftController Replacing;

    internal static bool IsReplacing(Thing thing) => thing != null && ReferenceEquals(Replacing, thing);

    internal static bool CanTakeOver(ThingDef incoming, ThingDef existing) =>
        incoming != null && existing != null &&
        Building_LiftController.IsControllerDef(incoming) && Building_LiftController.IsControllerDef(existing) &&
        Comp_ULS_ControllerDeck.IsWaterVariantDef(incoming) == Comp_ULS_ControllerDeck.IsWaterVariantDef(existing);

    internal static bool CanPairInPlace(ThingDef placing, ThingDef existing) =>
        placing != existing && CanTakeOver(placing, existing);

    internal static bool StateBlocks(Building_LiftController old, out string reasonKey)
    {
        if (old.InLiftProcess)
        {
            reasonKey = InLiftKey;
            return true;
        }

        if (ULS_LinkedRange.Compute(old).Count > 1)
        {
            reasonKey = LinkedRangeKey;
            return true;
        }

        reasonKey = null;
        return false;
    }

    internal static bool TryGetTarget(Map map, IntVec3 cell, ThingDef placing, out Building_LiftController old)
    {
        old = null;
        if (map == null || !cell.InBounds(map) ||
            !ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController found) ||
            !CanPairInPlace(placing, found.def))
        {
            return false;
        }

        old = found;
        return true;
    }

    internal static bool TryGetTargetFor(Thing constructible, out Building_LiftController old)
    {
        old = null;
        return constructible is Blueprint_Build or Frame && constructible.Spawned &&
               constructible.def.entityDefToBuild is ThingDef buildDef &&
               Building_LiftController.IsControllerDef(buildDef) &&
               TryGetTarget(constructible.Map, constructible.Position, buildDef, out old);
    }
}
