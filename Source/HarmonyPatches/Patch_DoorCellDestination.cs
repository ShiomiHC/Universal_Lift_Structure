namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(RCellFinder), "IsGoodDestinationFor")]
public static class Patch_RCellFinder_DoorCellDestination
{
    public static void Postfix(IntVec3 c, Pawn pawn, bool careAboutDanger, ref bool __result)
    {
        if (__result || pawn is not { Spawned: true })
        {
            return;
        }

        Map map = pawn.Map;
        ULS_CellPassage passage = ULS_PassageRules.Evaluate(map, c);
        if (!passage.Portal || passage.ForPawn(pawn).kind == ULS_PawnPassageKind.Blocked)
        {
            return;
        }

        if (careAboutDanger && c.GetTerrain(map).dangerous)
        {
            return;
        }

        if (!c.WalkableBy(map, pawn))
        {
            return;
        }

        if (c.IsForbidden(pawn))
        {
            return;
        }

        if (careAboutDanger && c.GetDangerFor(pawn, map) == Danger.Deadly)
        {
            return;
        }

        __result = true;
    }
}


[HarmonyPatch(typeof(FloatMenuOptionProvider_DraftedMove), "GetSingleOption")]
public static class Patch_DraftedMove_DoorCellClick
{
    public static bool Prefix(FloatMenuContext context, ref FloatMenuOption __result)
    {
        Pawn pawn = context.FirstSelectedPawn;
        IntVec3 clicked = context.ClickedCell;
        if (context.IsMultiselect || pawn is not { Spawned: true } || !clicked.IsValid ||
            !PortalPassableFor(context.map, clicked, pawn))
        {
            return true;
        }

        if (clicked == pawn.Position)
        {
            __result = null;
            return false;
        }

        AcceptanceReport report = FloatMenuOptionProvider_DraftedMove.PawnCanGoto(pawn, clicked);
        if (!report.Accepted)
        {
            __result = new FloatMenuOption(report.Reason, null);
            return false;
        }

        FloatMenuOption option = new FloatMenuOption("GoHere".Translate(), delegate
        {
            FloatMenuOptionProvider_DraftedMove.PawnGotoAction(clicked, pawn,
                RCellFinder.BestOrderedGotoDestNear(clicked, pawn));
        }, MenuOptionPriority.GoHere);
        option.isGoto = true;
        option.autoTakeable = true;
        option.autoTakeablePriority = 10f;
        __result = option;
        return false;
    }

    private static bool PortalPassableFor(Map map, IntVec3 cell, Pawn pawn)
    {
        ULS_CellPassage passage = ULS_PassageRules.Evaluate(map, cell);
        return passage.Portal && passage.ForPawn(pawn).kind != ULS_PawnPassageKind.Blocked;
    }
}
