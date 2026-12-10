using System.Reflection;
using System.Reflection.Emit;
using Verse.AI;

namespace Universal_Lift_Structure;

[HarmonyPatch]
public static class Patch_AutoGroupPathing
{
    [HarmonyPatch(typeof(PathGrid), nameof(PathGrid.CalculatedCostAt))]
    [HarmonyPrefix]
    public static void CalculatedCostAt_Prefix(PathGrid __instance, IntVec3 c, bool perceivedStatic)
    {
        Map map = __instance.map;
        if (perceivedStatic && map != null && c.InBounds(map) && !RecalcAlreadyRefreshed(map, c) &&
            ULS_MapComps.TryGet(map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            groupComp.PassageControllerAt(c)?.RefreshPassageFacts();
        }
    }

    [HarmonyPatch(typeof(PathGrid), nameof(PathGrid.CalculatedCostAt))]
    [HarmonyTranspiler]
    public static IEnumerable<CodeInstruction> CalculatedCostAt_Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        MethodInfo getItem = AccessTools.PropertyGetter(typeof(List<Thing>), "Item");
        FieldInfo mapField = AccessTools.Field(typeof(PathGrid), nameof(PathGrid.map));
        List<CodeInstruction> codes = new(instructions);
        int itemAt = codes.FindIndex(code => code.Calls(getItem));
        if (itemAt < 1 || itemAt + 1 >= codes.Count || !codes[itemAt + 1].IsStloc() || !codes[itemAt - 1].IsLdloc())
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_PathGridThingLoop_Missing", ULS_LogLocate.VanillaSite("PathGrid.CalculatedCostAt", ULS_LogText.Fragment("ULS_Log_Frag_PathGridThingLoop_Site"))));
        }

        int thingLocal = codes[itemAt + 1].LocalIndex();
        int indexLocal = codes[itemAt - 1].LocalIndex();
        int incrementAt = -1;
        for (int i = itemAt + 2; i + 3 < codes.Count; i++)
        {
            if (codes[i].IsLdloc() && codes[i].LocalIndex() == indexLocal && codes[i + 1].opcode == OpCodes.Ldc_I4_1 &&
                codes[i + 2].opcode == OpCodes.Add && codes[i + 3].IsStloc() && codes[i + 3].LocalIndex() == indexLocal)
            {
                incrementAt = i;
                break;
            }
        }

        if (incrementAt < 0)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_PathGridThingLoop_Missing", ULS_LogLocate.VanillaSite("PathGrid.CalculatedCostAt", ULS_LogText.Fragment("ULS_Log_Frag_PathGridThingLoop_Site"))));
        }

        Label next = generator.DefineLabel();
        codes[incrementAt].labels.Add(next);
        codes.InsertRange(itemAt + 2, new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldfld, mapField),
            new CodeInstruction(OpCodes.Ldarg_1),
            CodeInstruction.LoadLocal(thingLocal),
            new CodeInstruction(OpCodes.Call,
                AccessTools.Method(typeof(ULS_PassageRules), nameof(ULS_PassageRules.SkipInGridCost))),
            new CodeInstruction(OpCodes.Brtrue, next),
        });
        return codes;
    }

    [HarmonyPatch(typeof(PathGrid), nameof(PathGrid.CalculatedCostAt))]
    [HarmonyPostfix]
    public static void CalculatedCostAt_Postfix(PathGrid __instance, IntVec3 c, ref int __result)
    {
        Map map = __instance.map;
        if (map == null || !c.InBounds(map))
        {
            return;
        }

        ULS_CellPassage passage = ULS_PassageRules.Evaluate(map, c);
        if (passage.Grid == ULS_GridVerdict.Vanilla)
        {
            return;
        }

        if (passage.Grid == ULS_GridVerdict.Wall)
        {
            __result = PathGrid.ImpassableCost;
            return;
        }

        if (!Patch_PawnMoveCost_DeferPhysical.DeferPhysical)
        {
            __result = Math.Max(__result, passage.PhysicalCost);
        }
    }


    internal struct RecalcScope
    {
        public Map map;
        public IntVec3 cell;
        public bool refreshed;
    }

    [ULS_ScratchBuffer]
    private static RecalcScope s_Recalc;

    private static bool RecalcAlreadyRefreshed(Map map, IntVec3 c)
    {
        if (s_Recalc.map != map || s_Recalc.cell != c)
        {
            return false;
        }

        if (s_Recalc.refreshed)
        {
            return true;
        }

        s_Recalc.refreshed = true;
        return false;
    }

    [HarmonyPatch(typeof(Pathing), nameof(Pathing.RecalculatePerceivedPathCostAt))]
    [HarmonyPrefix]
    internal static void RecalculatePerceivedPathCostAt_Prefix(Map ___map, IntVec3 c, out RecalcScope __state)
    {
        __state = s_Recalc;
        s_Recalc = new RecalcScope { map = ___map, cell = c };
    }

    [HarmonyPatch(typeof(Pathing), nameof(Pathing.RecalculatePerceivedPathCostAt))]
    [HarmonyFinalizer]
    internal static void RecalculatePerceivedPathCostAt_Finalizer(RecalcScope __state)
    {
        s_Recalc = __state;
    }


    [HarmonyPatch(typeof(RegionTypeUtility), nameof(RegionTypeUtility.GetExpectedRegionType))]
    [HarmonyPostfix]
    public static void GetExpectedRegionType_Postfix(IntVec3 c, Map map, ref RegionType __result)
    {
        if (map == null || !c.InBounds(map) || c.GetDoor(map) != null)
        {
            return;
        }

        if (ULS_PassageRules.Evaluate(map, c).Portal)
        {
            __result = RegionType.Portal;
        }
    }


    [HarmonyPatch(typeof(Region), nameof(Region.Allows))]
    [HarmonyPostfix]
    public static void RegionAllows_Postfix(Region __instance, TraverseParms tp, ref bool __result)
    {
        if (__instance.type != RegionType.Portal ||
            !ULS_MapComps.TryGet(__instance.Map, out ULS_ControllerGroupMapComponent groupComp, out _) ||
            !groupComp.HasPassageCells)
        {
            return;
        }

        if (!ULS_PassageRules.TryGetPortalCell(__instance, out IntVec3 cell))
        {
            return;
        }

        ULS_CellPassage passage = ULS_PassageRules.Evaluate(__instance.Map, cell);
        if (__instance.door != null && !passage.inTransitDoor)
        {
            return;
        }

        if (!passage.Portal)
        {
            return;
        }

        if (passage.inTransitDoor && __instance.door != null && tp.canBashDoors &&
            tp.pawn != null && tp.pawn.HostileTo(__instance.door))
        {
            return;
        }

        switch (tp.mode)
        {
            case TraverseMode.ByPawn:
                __result = passage.ForPawn(tp.pawn).kind != ULS_PawnPassageKind.Blocked;
                return;
            case TraverseMode.NoPassClosedDoors:
            case TraverseMode.NoPassClosedDoorsOrWater:
                __result = passage.FreePassage;
                return;
        }
    }


    [HarmonyPatch(typeof(Thing), nameof(Thing.BlocksPawn))]
    [HarmonyPostfix]
    public static void BlocksPawn_Postfix(Thing __instance, Pawn p, ref bool __result)
    {
        if (!__result || __instance == null || p == null)
        {
            return;
        }

        Map map = __instance.Map;
        if (map == null)
        {
            return;
        }

        ULS_CellPassage passage = ULS_PassageRules.Evaluate(map, __instance.Position);
        if (passage.phase == ULS_PassagePhase.Closed && passage.closedPortal &&
            passage.ForPawn(p).kind != ULS_PawnPassageKind.Blocked)
        {
            __result = false;
        }
    }
}
