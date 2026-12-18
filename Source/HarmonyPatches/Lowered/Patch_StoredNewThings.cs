using System.Reflection;

using Verse.Sound;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(CompHatcher), nameof(CompHatcher.CompTick))]
internal static class Patch_LoweredEggRuined
{
    private static bool Prefix(CompHatcher __instance)
    {
        ThingWithComps egg = __instance.parent;
        if (!__instance.TemperatureDamaged || egg.ParentHolder is CompEggContainer ||
            !ULS_LoweredNewThings.TryGetContainer(egg, out Thing_ULS_ControllerContainer container) ||
            __instance.Props.hatcherPawn?.race?.GetCompProperties<CompProperties_EggLayer>() is not { } eggLayer)
        {
            return true;
        }

        Map map = egg.MapHeld;
        IntVec3 anchor = egg.PositionHeld;
        Thing unfertilized = ThingMaker.MakeThing(eggLayer.eggUnfertilizedDef);
        unfertilized.stackCount = egg.stackCount;
        using (container.HoldOpen())
        {
            int stowedTray = ULS_LoweredNewThings.StowedTrayOf(egg);
            egg.Destroy();
            ULS_LoweredNewThings.PutIn(unfertilized, container, anchor, map, stowedTray, out _);
        }

        return false;
    }
}

[HarmonyPatch(typeof(ResurrectionUtility), nameof(ResurrectionUtility.TryResurrect))]
internal static class Patch_LoweredResurrect
{
    private struct State
    {
        internal Thing_ULS_ControllerContainer container;
        internal IntVec3 anchor;
        internal Map map;
        internal int stowedTray;
        internal Thing_ULS_ControllerContainer.HoldOpenScope holdOpen;
    }

    private static void Prefix(Pawn pawn, out State __state)
    {
        __state = default;
        if (pawn?.Corpse is { } corpse && ULS_LoweredNewThings.TryGetContainer(corpse, out Thing_ULS_ControllerContainer container))
        {
            __state = new State
            {
                container = container,
                anchor = corpse.PositionHeld,
                map = corpse.MapHeld,
                stowedTray = ULS_LoweredNewThings.StowedTrayOf(corpse),
                holdOpen = container.HoldOpen(),
            };
        }
    }

    private static void Postfix(Pawn pawn, bool __result, State __state)
    {
        if (__state.container != null && __result && !pawn.Spawned && pawn.ParentHolder == null)
        {
            ULS_LoweredNewThings.PutIn(pawn, __state.container, __state.anchor, __state.map, __state.stowedTray, out _);
        }
    }

    private static void Finalizer(State __state)
    {
        if (__state.container != null)
        {
            __state.holdOpen.Dispose();
        }
    }
}

[HarmonyPatch(typeof(Hediff_DeathRefusal), "Resurrect")]
internal static class Patch_LoweredDeathRefusalResurrect
{
    private static readonly AccessTools.FieldRef<Hediff_DeathRefusal, Sustainer> SustainerField =
        AccessTools.FieldRefAccess<Hediff_DeathRefusal, Sustainer>("resurrectSustainer");

    private static readonly AccessTools.FieldRef<Hediff_DeathRefusal, bool> ResurrectingField =
        AccessTools.FieldRefAccess<Hediff_DeathRefusal, bool>("resurrecting");

    private static bool Prefix(Hediff_DeathRefusal __instance)
    {
        Pawn pawn = __instance.pawn;
        if (pawn.Corpse is not { } corpse || !ULS_LoweredPresence.InComponentContainer(corpse))
        {
            return true;
        }

        SustainerField(__instance)?.End();
        ResurrectingField(__instance) = false;
        pawn.Drawer.renderer.SetAnimation(null);
        ResurrectionUtility.TryResurrect(pawn, new ResurrectionParams
        {
            gettingScarsChance = 0.1f,
            canKidnap = false,
            canTimeoutOrFlee = false,
            useAvoidGridSmart = true,
            canSteal = false,
            invisibleStun = true
        });
        if (__instance.UsesLeft == 0)
        {
            __instance.Severity = 0f;
        }

        pawn.health.AddHediff(HediffDefOf.DeathRefusalSickness);
        return false;
    }
}

[HarmonyPatch(typeof(Hediff_ShardHolder), nameof(Hediff_ShardHolder.Notify_PawnKilled))]
internal static class Patch_LoweredShardDrop
{
    private static bool Prefix(Hediff_ShardHolder __instance)
    {
        Pawn pawn = __instance.pawn;
        if (!ULS_LoweredDeathScope.TryGet(pawn, out Thing_ULS_ControllerContainer container))
        {
            return true;
        }

        Map map = container.MapHeld;
        Thing shard = ThingMaker.MakeThing(ThingDefOf.Shard);
        if (!ULS_LoweredNewThings.PutIn(shard, container, pawn.Position, map, ULS_LoweredNewThings.StowedTrayOf(pawn), out _))
        {
            return false;
        }

        shard.SetForbidden(!map.areaManager.Home[pawn.Position]);
        string text = pawn.LabelShort;
        if (pawn.IsMutant)
        {
            text = Find.ActiveLanguageWorker.WithDefiniteArticle(pawn.mutant.Def.label);
        }
        else if (pawn.Name == null)
        {
            text = Find.ActiveLanguageWorker.WithDefiniteArticle(text);
        }

        Messages.Message("MessageShardDropped".Translate(text).CapitalizeFirst(), shard, MessageTypeDefOf.NeutralEvent);
        return false;
    }
}

[HarmonyPatch(typeof(Hediff_Shambler), nameof(Hediff_Shambler.Notify_PawnDied))]
internal static class Patch_LoweredBioferriteDrop
{
    private const float Chance = 0.04f;
    private const int Amount = 10;

    private static void Prefix(Hediff_Shambler __instance)
    {
        Pawn pawn = __instance.pawn;
        if (pawn.timesRaisedAsShambler != 1 || pawn.Corpse is not { } corpse ||
            !ULS_LoweredNewThings.TryGetContainer(corpse, out Thing_ULS_ControllerContainer container) || !Rand.Chance(Chance))
        {
            return;
        }

        Thing bioferrite = ThingMaker.MakeThing(ThingDefOf.Bioferrite);
        bioferrite.stackCount = Amount;
        if (ULS_LoweredNewThings.PutIn(bioferrite, container, corpse.PositionHeld, corpse.MapHeld, ULS_LoweredNewThings.StowedTrayOf(corpse), out _))
        {
            bioferrite.SetForbidden(true);
        }
    }
}

[HarmonyPatch(typeof(RevenantUtility), nameof(RevenantUtility.OnRevenantDeath))]
internal static class Patch_LoweredRevenantDeath
{
    private static bool Prefix(Pawn pawn)
    {
        if (!ULS_LoweredDeathScope.TryGet(pawn, out Thing_ULS_ControllerContainer container))
        {
            return true;
        }

        Map map = container.MapHeld;
        Find.LetterStack.ReceiveLetter("LetterLabelRevenantKilled".Translate(), "LetterRevenantKilled".Translate(),
            LetterDefOf.PositiveEvent, new LookTargets(pawn.Position, map));
        Thing spine = ThingMaker.MakeThing(ThingDefOf.RevenantSpine);
        spine.TryGetComp<CompBiosignatureOwner>().biosignature = pawn.TryGetComp<CompRevenant>().biosignature;
        ULS_LoweredNewThings.PutIn(spine, container, pawn.Position, map, ULS_LoweredNewThings.StowedTrayOf(pawn), out _);
        return false;
    }
}

[HarmonyPatch(typeof(MinifiedTree), nameof(MinifiedTree.Destroy))]
internal static class Patch_LoweredMinifiedTreeDeath
{
    private static readonly MethodInfo TryPlaceThing = AccessTools.Method(typeof(GenPlace), nameof(GenPlace.TryPlaceThing),
        new[] { typeof(Thing), typeof(IntVec3), typeof(Map), typeof(ThingPlaceMode), typeof(Action<Thing, int>),
            typeof(Predicate<IntVec3>), typeof(Rot4?), typeof(int) });

    private static readonly MethodInfo Redirect = AccessTools.Method(typeof(ULS_LoweredPlaceRedirect), nameof(ULS_LoweredPlaceRedirect.Place));

    private static void Prefix(MinifiedTree __instance, out ULS_LoweredPlaceRedirect.Scope __state)
    {
        __state = __instance.InnerThing != null && ULS_LoweredNewThings.TryGetContainer(__instance, out Thing_ULS_ControllerContainer container)
            ? ULS_LoweredPlaceRedirect.Begin(container, __instance.PositionHeld, __instance.MapHeld, __instance)
            : default;
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        int replaced = 0;
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(TryPlaceThing))
            {
                instruction.operand = Redirect;
                replaced++;
            }

            yield return instruction;
        }

        if (replaced == 0)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_LoweredPatch_Missing",
                ULS_LogLocate.VanillaSite(original.DeclaringType?.FullName + "." + original.Name, ULS_LogText.Fragment("ULS_Log_Frag_LoweredPatch_CallSite", "GenPlace.TryPlaceThing"))));
        }
    }

    private static void Finalizer(ULS_LoweredPlaceRedirect.Scope __state) => __state.End();
}
