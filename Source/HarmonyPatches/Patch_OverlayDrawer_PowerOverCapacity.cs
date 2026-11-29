using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(OverlayDrawer), nameof(OverlayDrawer.DrawAllOverlays))]
internal static class Patch_OverlayDrawer_PowerOverCapacity
{
    internal static readonly ULS_PresentationFallback Fallback =
        new ULS_PresentationFallback();

    internal static readonly Action<OverlayDrawer, Thing, Material, int, bool> RenderPulsing = ResolveRenderPulsing();

    private static Action<OverlayDrawer, Thing, Material, int, bool> ResolveRenderPulsing()
    {
        MethodInfo method = AccessTools.Method(typeof(OverlayDrawer), "RenderPulsingOverlay",
            new[] { typeof(Thing), typeof(Material), typeof(int), typeof(bool) });
        return method == null
            ? null
            : AccessTools.MethodDelegate<Action<OverlayDrawer, Thing, Material, int, bool>>(method);
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = instructions.ToList();
        MethodInfo getKey = AccessTools.PropertyGetter(typeof(KeyValuePair<Thing, OverlayTypes>), "Key");
        MethodInfo getValue = AccessTools.PropertyGetter(typeof(KeyValuePair<Thing, OverlayTypes>), "Value");
        int keyStore = SingleLowerInAfter(codes, getKey);
        int valueStore = SingleLowerInAfter(codes, getValue);
        if (keyStore < 0 || valueStore <= keyStore || RenderPulsing == null)
        {
            Fallback.MarkMissing();
            ULS_LogText.Report("ULS_Log_Warning_Visual_PowerOverCapacity_OverlaySites", ULS_LogLocate.VanillaSite("OverlayDrawer.DrawAllOverlays", ULS_LogText.Fragment("ULS_Log_Frag_PowerOverCapacity_OverlaySite")));
            return codes;
        }

        codes.InsertRange(valueStore + 1, new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0),
            CodeInstruction.LoadLocal(codes[keyStore].LocalIndex()),
            CodeInstruction.LoadLocal(codes[valueStore].LocalIndex()),
            CodeInstruction.Call(typeof(ULS_PowerSupplyMarker), nameof(ULS_PowerSupplyMarker.RenderIfMarked))
        });
        return codes;
    }

    private static int SingleLowerInAfter(List<CodeInstruction> codes, MethodInfo getter)
    {
        int call = -1;
        for (int i = 0; i < codes.Count; i++)
        {
            if (codes[i].Calls(getter))
            {
                if (call >= 0)
                {
                    return -1;
                }

                call = i;
            }
        }

        if (call < 0)
        {
            return -1;
        }

        for (int i = call + 1; i < codes.Count; i++)
        {
            if (codes[i].IsStloc())
            {
                return i;
            }
        }

        return -1;
    }
}
