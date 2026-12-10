using RimWorld.Planet;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(Dialog_MapSearch), "SearchSet", MethodType.Getter)]
internal static class Patch_MapSearch_SearchSet
{
    internal static readonly AccessTools.FieldRef<Dialog_MapSearch, Map> MapField =
        AccessTools.FieldRefAccess<Dialog_MapSearch, Map>("map");

    private static void Postfix(Dialog_MapSearch __instance, ref List<Thing> __result)
    {
        if (ULS_ControllerContainerMapComponent.For(MapField(__instance)) is not { } component)
        {
            return;
        }

        List<Thing> result = new List<Thing>(__result);
        IReadOnlyList<Thing_ULS_ControllerContainer> containers = component.AllContainers;
        for (int i = 0; i < containers.Count; i++)
        {
            IReadOnlyList<ULS_LoweredRecord> records = containers[i].Records;
            for (int j = 0; j < records.Count; j++)
            {
                if (records[j].thing is { Destroyed: false } thing)
                {
                    result.Add(thing);
                }
            }
        }

        __result = result;
    }
}

[HarmonyPatch(typeof(Dialog_MapSearch), "CheckAnyElementRemoved")]
internal static class Patch_MapSearch_Reconcile
{
    private static readonly Action<Dialog_MapSearch, Thing> TryAddElement =
        AccessTools.MethodDelegate<Action<Dialog_MapSearch, Thing>>(AccessTools.Method(typeof(Dialog_MapSearch), "TryAddElement"));

    private static void Postfix(Dialog_MapSearch __instance)
    {
        if (ULS_ControllerContainerMapComponent.For(Patch_MapSearch_SearchSet.MapField(__instance)) is not { } component)
        {
            return;
        }

        IReadOnlyList<Thing_ULS_ControllerContainer> containers = component.AllContainers;
        for (int i = 0; i < containers.Count; i++)
        {
            IReadOnlyList<ULS_LoweredRecord> records = containers[i].Records;
            for (int j = 0; j < records.Count; j++)
            {
                if (records[j].thing is { Destroyed: false } thing && !__instance.IsListed(thing))
                {
                    TryAddElement(__instance, thing);
                }
            }
        }
    }
}

[HarmonyPatch(typeof(Dialog_MapSearch), "ClikedOnElement")]
internal static class Patch_MapSearch_Click
{
    private static void Prefix(ref Thing element)
    {
        if (element != null && ULS_LoweredPresence.InComponentContainer(element) &&
            ULS_LoweredSubtree.ControllerFor(element) is { } controller)
        {
            element = controller;
        }
    }
}

[HarmonyPatch(typeof(Alert_MinifiedTreeAboutToDie), "TreesAboutToDie", MethodType.Getter)]
internal static class Patch_Alert_LoweredTreesAboutToDie
{
    private const int WarnTicks = 60000;

    private static void Postfix(List<Thing> __result)
    {
        List<Map> maps = Find.Maps;
        for (int m = 0; m < maps.Count; m++)
        {
            if (ULS_ControllerContainerMapComponent.For(maps[m]) is not { } component)
            {
                continue;
            }

            IReadOnlyList<Thing_ULS_ControllerContainer> containers = component.AllContainers;
            for (int i = 0; i < containers.Count; i++)
            {
                IReadOnlyList<ULS_LoweredRecord> records = containers[i].Records;
                for (int j = 0; j < records.Count; j++)
                {
                    if (records[j].thing is MinifiedTree { Destroyed: false } tree && tree.TicksTillDeath <= WarnTicks)
                    {
                        __result.Add(tree);
                    }
                }
            }
        }
    }
}

[HarmonyPatch(typeof(SelectionDrawer), nameof(SelectionDrawer.DrawSelectionBracketFor))]
internal static class Patch_SelectionDrawer_LoweredBracket
{
    private static readonly System.Reflection.MethodInfo DrawPosHeldGetter =
        AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.DrawPosHeld));

    private static readonly System.Reflection.MethodInfo DrawPosHeldOrControllerMethod =
        AccessTools.Method(typeof(Patch_SelectionDrawer_LoweredBracket), nameof(DrawPosHeldOrController));

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        int replaced = 0;
        for (int i = 0; i < codes.Count; i++)
        {
            if (codes[i].Calls(DrawPosHeldGetter))
            {
                codes[i].opcode = System.Reflection.Emit.OpCodes.Call;
                codes[i].operand = DrawPosHeldOrControllerMethod;
                replaced++;
            }
        }

        if (replaced == 0)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_LoweredSelection_NoDrawPosHeld",
                ULS_LogLocate.VanillaSite("SelectionDrawer.DrawSelectionBracketFor",
                    ULS_LogText.Fragment("ULS_Log_Frag_LoweredSelection_NoDrawPosHeldSite")));
        }

        return codes;
    }

    internal static Vector3? DrawPosHeldOrController(Thing thing)
    {
        if (thing.DrawPosHeld is { } held)
        {
            return held;
        }

        return ULS_LoweredPresence.InComponentContainer(thing) && ULS_LoweredSubtree.ControllerFor(thing) is { } controller
            ? controller.DrawPos
            : null;
    }
}

[HarmonyPatch(typeof(CameraJumper), nameof(CameraJumper.GetAdjustedTarget))]
internal static class Patch_CameraJumper_LoweredTarget
{
    private static void Postfix(GlobalTargetInfo target, ref GlobalTargetInfo __result)
    {
        if (target.HasThing && target.Thing is { Spawned: false } thing && ULS_LoweredPresence.InComponentContainer(thing) &&
            ULS_LoweredSubtree.ControllerFor(thing) is { } controller)
        {
            __result = controller;
        }
    }
}
