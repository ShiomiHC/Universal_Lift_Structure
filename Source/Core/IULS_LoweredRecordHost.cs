namespace Universal_Lift_Structure;

internal interface IULS_LoweredRecordHost : IThingHolder
{
    IntVec3 AnchorOf(ULS_LoweredRecord record);

    Rot4 RotationOf(ULS_LoweredRecord record);

    CellRect FootprintOf(ULS_LoweredRecord record);
}
