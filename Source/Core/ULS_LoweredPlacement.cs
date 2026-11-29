namespace Universal_Lift_Structure;

internal static class ULS_LoweredPlacement
{
    internal static IntVec3 Anchor(ULS_LoweredRecord record) => record.thing?.Position ?? IntVec3.Invalid;

    internal static Rot4 Rotation(ULS_LoweredRecord record) => record.rotation;

    internal static CellRect Footprint(ULS_LoweredRecord record) =>
        record.thing == null ? CellRect.Empty : FootprintAt(record.thing, record.thing.Position, record.rotation);

    internal static CellRect FootprintAt(Thing thing, IntVec3 anchor, Rot4 rotation) =>
        ULS_LoweredThingWorker.For(thing).Footprint(thing, anchor, rotation);
}
