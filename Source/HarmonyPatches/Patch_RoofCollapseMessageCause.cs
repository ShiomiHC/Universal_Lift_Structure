using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

[ULS_PresentationPatch(staticAppearance: true)]
[HarmonyPatch(typeof(RoofCollapseBufferResolver), nameof(RoofCollapseBufferResolver.CollapseRoofsMarkedToCollapse))]
public static class Patch_RoofCollapseMessageCause
{
    private static readonly MethodInfo CurrentKeyMethod =
        AccessTools.Method(typeof(ULS_RoofCollapseCause), nameof(ULS_RoofCollapseCause.CurrentKey));

    public static void Prefix(Map ___map)
    {
        ULS_RoofCollapseCause.BeginCollapse(___map);
    }

    public static void Finalizer()
    {
        ULS_RoofCollapseCause.EndCollapse();
    }

    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        List<CodeInstruction> sites = codes
            .Where(code => code.opcode == OpCodes.Ldstr && code.operand is "RoofCollapsed").ToList();
        if (sites.Count != 2)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_RoofCollapse_ReplaceSites", ULS_LogLocate.VanillaSite("RoofCollapseBufferResolver.CollapseRoofsMarkedToCollapse", ULS_LogText.Fragment("ULS_Log_Frag_RoofCollapse_ReplaceSite")));
            return codes;
        }

        foreach (CodeInstruction site in sites)
        {
            site.opcode = OpCodes.Call;
            site.operand = CurrentKeyMethod;
        }

        return codes;
    }
}
