using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch]
internal static class Patch_VehiclePlatformIndicators_SelectionBracket
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    private static MethodBase target;

    public static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        target = AccessTools.Method("Vehicles.Patch_Rendering:DrawSelectionBracketsVehicles");
        if (target == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_Vehicle_BracketTargetMissing", ULS_VehicleLocate.Member("Patch_Rendering.DrawSelectionBracketsVehicles"));
            return false;
        }

        return true;
    }

    public static MethodBase TargetMethod() => target;

    private static bool Prefix(object obj, ref bool __result)
    {
        if (!Fallback.Missing || !Fallback.Suppresses(ULS_PlatformIndicatorSink.Sinking(obj)))
        {
            return true;
        }

        __result = false;
        return false;
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = instructions.ToList();
        MethodInfo getDrawPos = AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.DrawPos));
        List<int> sites = Enumerable.Range(0, codes.Count).Where(i => codes[i].Calls(getDrawPos)).ToList();
        if (sites.Count != 1 || sites[0] == 0 || !codes[sites[0] - 1].IsLdloc())
        {
            Fallback.MarkMissing();
            ULS_LogText.Report("ULS_Log_Warning_Visual_Vehicle_BracketSites", ULS_VehicleLocate.Site("Patch_Rendering.DrawSelectionBracketsVehicles", ULS_LogText.Fragment("ULS_Log_Frag_Vehicle_BracketSite")));
            return codes;
        }

        codes.InsertRange(sites[0] + 1, new[]
        {
            codes[sites[0] - 1].Clone(),
            new CodeInstruction(OpCodes.Call,
                AccessTools.Method(typeof(ULS_PlatformIndicatorSink), nameof(ULS_PlatformIndicatorSink.LowerBracketCenter)))
        });
        return codes;
    }
}
