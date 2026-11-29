using HarmonyLib;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimProjectZ;

[StaticConstructorOnStartup]
internal static class ULS_IsoRimProjectZCompat
{
    private const string HarmonyId = "shiomi.UniversalLiftStructure.IsoRimProjectZ";

    static ULS_IsoRimProjectZCompat()
    {
        ULS_LiftCompatHooks.RegisterExternalCellCheck(
            new ULS_ExternalCellCheck(ULS_PZ_WallBelow.Missing, "ULS_Reason_Group_NoSupportBelow"));
        PlaceWorker_ULS_PZ_WallBelow.AttachToControllerDefs();
        ULS_FloorCompatHooks.IsLiftColumn = ULS_PZ_WallBelow.IsLiftColumn;
        ULS_FloorCompatHooks.StackedCell = static (map, c, up) => ProjectZ.Api.StackedCell(c, map, up);
        new HarmonyLib.Harmony(HarmonyId).PatchAll(typeof(ULS_IsoRimProjectZCompat).Assembly);
    }
}
