using System;
using Aquariums;
using HarmonyLib;
using Verse;

namespace Universal_Lift_Structure.Compat.WithAquariums;

[ULS_PresentationPatch]
[HarmonyPatch(typeof(AquariumFish), "Draw", new Type[0])]
internal static class Patch_AquariumFishDraw
{
    internal struct DrawState
    {
        internal ULS_PlatformPawnDraw.ScopeToken scope;
        internal bool hosted;
    }

    private static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(AquariumFish), "Draw", Type.EmptyTypes) != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_Aquariums_DrawMissing",
            ULS_LogLocate.Member(ULS_LogLocate.Mod("Nightmare.Aquariums"), "AquariumFish.Draw"));
        return false;
    }

    private static void Prefix(AquariumFish __instance, out DrawState __state)
    {
        __state = default;
        if (__instance.CurrentTank is not Building { Spawned: true } tank)
        {
            return;
        }

        __state.hosted = ULS_DrawCompatHooks.HostedDrawBegin?.Invoke(tank) == true;
        if (ULS_LiftPresentation.AnimationActive(tank.Map) &&
            ULS_MapComps.TryGet(tank.Map, out ULS_ControllerGroupMapComponent groups, out _) &&
            groups.RenderView.TryGetPlatformStructureRun(tank, out ULS_GroupLiftRun run))
        {
            __state.scope = ULS_PlatformContentDraw.PushHostedScope(tank, run);
        }
    }

    private static void Finalizer(DrawState __state)
    {
        ULS_PlatformPawnDraw.Pop(__state.scope);
        if (__state.hosted)
        {
            ULS_DrawCompatHooks.HostedDrawEnd();
        }
    }
}
