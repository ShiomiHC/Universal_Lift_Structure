namespace Universal_Lift_Structure;

public static class ULS_DoorwayShape
{
    public static bool IsDoorway(Region region) => region.type == RegionType.Portal;

    public static bool IsDoorway(District district) =>
        district.RegionCount == 1 && IsDoorway(district.Regions[0]);

    public static bool IsDoorway(Room room) =>
        room.DistrictCount == 1 && IsDoorway(room.Districts[0]);

    public static bool CountsTowardSearch(Region region) => !IsDoorway(region);
}
