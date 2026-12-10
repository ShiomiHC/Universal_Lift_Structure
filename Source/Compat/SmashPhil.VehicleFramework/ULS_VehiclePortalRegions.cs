using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Universal_Lift_Structure;
using Vehicles;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

internal static class ULS_VehiclePortalRegions
{
    internal const string Category = "ULS.Vehicles.PortalRegions";

    internal enum RoomsForm
    {
        Unknown,

        EarlyReturn,

        Continues
    }

    internal static MethodInfo ExpectedRegionType { get; private set; }

    internal static MethodInfo AttachRooms { get; private set; }

    internal static MethodInfo FloodFill { get; private set; }

    internal static bool Enabled { get; private set; }

    internal static bool Probe()
    {
        ExpectedRegionType = AccessTools.Method("Vehicles.RegionSourceNormal:Vehicles.IRegionSource.ExpectedRegionType");
        AttachRooms = AccessTools.Method(typeof(VehicleRegionAndRoomUpdater), "CreateOrAttachToExistingRooms");
        System.Type filler = AccessTools.Inner(typeof(VehicleRegionMaker), "FloodFiller");
        FloodFill = filler == null ? null : AccessTools.Method(filler, "FloodFill");
        string missing = ULS_VehicleProbe.FirstMissing(
            ("RegionSourceNormal.ExpectedRegionType", ULS_VehicleProbe.HasParameters(ExpectedRegionType, "cell", "manager")),
            ("VehicleRegionAndRoomUpdater.CreateOrAttachToExistingRooms", AttachRooms != null),
            ("VehicleRegionMaker.FloodFiller.FloodFill", ULS_VehicleProbe.HasParameters(FloodFill, "start", "region")));
        if (missing != null)
        {
            Enabled = false;
            ULS_LogText.Report("ULS_Log_Error_Gameplay_Vehicle_PortalRegionsMissing", ULS_VehicleLocate.Member(missing));
            return false;
        }

        Record(Classify(PatchProcessor.GetOriginalInstructions(AttachRooms), out _, out _));
        return Enabled;
    }

    internal static void RewriteRooms(List<CodeInstruction> codes)
    {
        RoomsForm form = Classify(codes, out int exitAt, out object nextGroup);
        Record(form);
        if (form == RoomsForm.EarlyReturn)
        {
            codes[exitAt].opcode = OpCodes.Br;
            codes[exitAt].operand = nextGroup;
        }
    }

    internal static RoomsForm Classify(List<CodeInstruction> codes, out int exitAt, out object nextGroup)
    {
        exitAt = -1;
        nextGroup = null;
        MethodInfo setRoom = AccessTools.PropertySetter(typeof(VehicleRegion), nameof(VehicleRegion.Room));
        RoomsForm form = RoomsForm.Unknown;
        for (int i = 0; i + 1 < codes.Count; i++)
        {
            if (!codes[i].Calls(setRoom))
            {
                continue;
            }

            if (Leaves(codes, i + 1))
            {
                exitAt = i + 1;
                break;
            }

            if (IsJump(codes[i + 1]))
            {
                form = RoomsForm.Continues;
            }
        }

        if (exitAt < 0)
        {
            return form;
        }

        for (int i = exitAt + 1; i < codes.Count; i++)
        {
            if (IsJump(codes[i]) && !Leaves(codes, i))
            {
                nextGroup = codes[i].operand;
                return RoomsForm.EarlyReturn;
            }
        }

        return RoomsForm.Unknown;
    }

    private static void Record(RoomsForm form)
    {
        Enabled = form != RoomsForm.Unknown;
        if (!Enabled)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_Vehicle_PortalRoomsMissing", ULS_VehicleLocate.Site("VehicleRegionAndRoomUpdater.CreateOrAttachToExistingRooms", ULS_LogText.Fragment("ULS_Log_Frag_Vehicle_PortalRoomsSite")));
        }
    }

    private static bool IsJump(CodeInstruction code) => code.opcode == OpCodes.Br || code.opcode == OpCodes.Br_S;

    private static bool Leaves(List<CodeInstruction> codes, int at) =>
        codes[at].opcode == OpCodes.Ret ||
        (IsJump(codes[at]) && codes[at].operand is Label target &&
         codes.First(code => code.labels.Contains(target)).opcode == OpCodes.Ret);
}
