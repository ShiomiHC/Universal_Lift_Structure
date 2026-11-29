using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(StudyManager), nameof(StudyManager.StudyAnomaly))]
internal static class Patch_LoweredStudyMote
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo parentHolderGetter = AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.ParentHolder));
        MethodInfo replacement = AccessTools.Method(typeof(ULS_LoweredPresence), nameof(ULS_LoweredPresence.MoteParentThing));
        List<CodeInstruction> codes = instructions.ToList();
        int site = -1;
        for (int i = 0; i + 1 < codes.Count; i++)
        {
            if (codes[i].Calls(parentHolderGetter) && codes[i + 1].opcode == OpCodes.Isinst
                                                   && Equals(codes[i + 1].operand, typeof(Thing)))
            {
                site = i;
                break;
            }
        }

        if (site < 0)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_LoweredPatch_Missing",
                ULS_LogLocate.VanillaSite(typeof(StudyManager).FullName + "." + nameof(StudyManager.StudyAnomaly),
                    ULS_LogText.Fragment("ULS_Log_Frag_LoweredPatch_CallSite", "Thing.ParentHolder"))));
        }

        codes[site].opcode = OpCodes.Call;
        codes[site].operand = replacement;
        codes[site + 1].opcode = OpCodes.Nop;
        codes[site + 1].operand = null;
        return codes;
    }
}
