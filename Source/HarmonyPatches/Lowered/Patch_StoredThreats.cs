using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(MetalhorrorUtility), nameof(MetalhorrorUtility.SpawnMetalhorror))]
internal static class Patch_LoweredMetalhorrorEmerge
{
    private static bool Prefix(Pawn infected, Hediff_MetalhorrorImplant hediff, ref Pawn __result)
    {
        if (hediff == null || !ModsConfig.AnomalyActive || !ULS_LoweredSubtree.TryGetHost(infected, out Thing host) ||
            host is not Thing_ULS_ControllerContainer container)
        {
            return true;
        }

        Pawn horror = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Metalhorror, Faction.OfEntities));
        CompMetalhorror comp = horror.TryGetComp<CompMetalhorror>();
        comp.emergedFrom = infected;
        comp.implantSource = hediff.ImplantSource;
        int hours = hediff.ageTicks / 2500;
        horror.ageTracker.LockCurrentLifeStageIndex(hours <= 24 ? 0 : hours <= 72 ? 1 : 2);
        horror.ageTracker.AgeBiologicalTicks = hediff.ageTicks;
        horror.ageTracker.AgeChronologicalTicks = hediff.ageTicks;
        infected.health.RemoveHediff(hediff);
        if (!ULS_LoweredNewThings.PutIn(horror, container, infected.PositionHeld, infected.MapHeld, ULS_LoweredNewThings.StowedTrayOf(infected), out ULS_LoweredRecord record))
        {
            __result = null;
            return false;
        }

        record.entityBreakout = true;
        Find.BattleLog.Add(new BattleLogEntry_Event(infected, RulePackDefOf.Event_MetalhorrorEmerged, horror));
        horror.stances.stunner.StunFor(60, null, addBattleLog: false);
        __result = horror;
        return false;
    }
}

[HarmonyPatch]
internal static class Patch_LoweredMetalhorrorFilth
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return Require(AccessTools.Method(typeof(Hediff_MetalhorrorImplant), "FilthTick"), "Hediff_MetalhorrorImplant.FilthTick");
        yield return Require(AccessTools.Method(typeof(Hediff_MetalhorrorImplant), "DoEmergingEffects"),
            "Hediff_MetalhorrorImplant.DoEmergingEffects");
    }

    private static MethodBase Require(MethodBase method, string name) =>
        method ?? throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_LoweredPatch_Missing", ULS_LogLocate.VanillaMember(name)));

    private static bool Prefix(Hediff_MetalhorrorImplant __instance) =>
        !ULS_LoweredPresence.InComponentContainer(__instance.pawn);
}

[HarmonyPatch(typeof(UnnaturalCorpseTracker), "AwakeningTick")]
internal static class Patch_LoweredCorpseAwakening
{
    private static readonly AccessTools.FieldRef<UnnaturalCorpseTracker, UnnaturalCorpse> CorpseField =
        AccessTools.FieldRefAccess<UnnaturalCorpseTracker, UnnaturalCorpse>("corpse");

    private static readonly MethodInfo Spawn = AccessTools.Method(typeof(GenSpawn), nameof(GenSpawn.Spawn),
        new[] { typeof(Thing), typeof(IntVec3), typeof(Map), typeof(WipeMode) });

    private static readonly MethodInfo Redirect = AccessTools.Method(typeof(ULS_LoweredSpawnRedirect), nameof(ULS_LoweredSpawnRedirect.Spawn));

    private static void Prefix(UnnaturalCorpseTracker __instance, out ULS_LoweredSpawnRedirect.Scope __state)
    {
        __state = CorpseField(__instance) is { } corpse && ULS_LoweredNewThings.TryGetContainer(corpse, out Thing_ULS_ControllerContainer container)
            ? ULS_LoweredSpawnRedirect.Begin(container, corpse.PositionHeld, corpse.MapHeld, corpse)
            : default;
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        int replaced = 0;
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(Spawn))
            {
                instruction.operand = Redirect;
                replaced++;
            }

            yield return instruction;
        }

        if (replaced == 0)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_LoweredPatch_Missing",
                ULS_LogLocate.VanillaSite(original.DeclaringType?.FullName + "." + original.Name, ULS_LogText.Fragment("ULS_Log_Frag_LoweredPatch_CallSite", "GenSpawn.Spawn"))));
        }
    }

    private static void Finalizer(ULS_LoweredSpawnRedirect.Scope __state) => __state.End();
}

[HarmonyPatch(typeof(UnnaturalCorpseTracker), "AwokenTick")]
internal static class Patch_LoweredAwokenTick
{
    private static readonly AccessTools.FieldRef<UnnaturalCorpseTracker, bool> FinishedField =
        AccessTools.FieldRefAccess<UnnaturalCorpseTracker, bool>("awokenFinished");

    private static bool Prefix(UnnaturalCorpseTracker __instance)
    {
        Pawn awoken = __instance.AwokenPawn;
        if (FinishedField(__instance) || awoken == null || !ULS_LoweredPresence.InComponentContainer(awoken))
        {
            return true;
        }

        if (awoken.Downed && !awoken.Dead && !awoken.health.hediffSet.HasHediff(HediffDefOf.RapidRegeneration))
        {
            awoken.Kill(null, null);
        }

        if (!awoken.Dead)
        {
            return false;
        }

        Find.LetterStack.ReceiveLetter("UnnaturalCorpseAwokenDefeatedLetter".Translate(),
            "UnnaturalCorpseAwokenDefeatedLetterDesc".Translate(__instance.Haunted.Named("PAWN")), LetterDefOf.PositiveEvent, awoken);
        if (awoken.Corpse is { } corpse && corpse.ParentHolder is Thing_ULS_ControllerContainer container)
        {
            Map map = corpse.MapHeld;
            IntVec3 anchor = corpse.Position;
            using (container.HoldOpen())
            {
                int stowedTray = ULS_LoweredNewThings.StowedTrayOf(corpse);
                corpse.Destroy();
                ULS_LoweredNewThings.PutIn(ThingMaker.MakeThing(ThingDefOf.Shard), container, anchor, map, stowedTray, out _);
            }
        }

        FinishedField(__instance) = true;
        return false;
    }
}

[HarmonyPatch]
internal static class Patch_LoweredUnnaturalCorpseHunt
{
    private static readonly MethodInfo SpawnedParentOrMeGetter =
        AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.SpawnedParentOrMe));

    private static readonly MethodInfo Replacement =
        AccessTools.Method(typeof(ULS_LoweredPresence), nameof(ULS_LoweredPresence.SpawnedParentOrController));

    private static IEnumerable<MethodBase> TargetMethods()
    {
        const BindingFlags Declared = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static
                                      | BindingFlags.Public | BindingFlags.NonPublic;
        List<MethodBase> targets = new List<MethodBase>
        {
            AccessTools.Method(typeof(JobGiver_UnnaturalCorpseAttack), "TryGiveJob"),
            AccessTools.Method(typeof(JobGiver_UnnaturalCorpseSkip), "TryGetCellAlongPath"),
        };
        if (targets.Contains(null))
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_LoweredPatch_Missing", ULS_LogLocate.VanillaMember("JobGiver_UnnaturalCorpseAttack.TryGiveJob / JobGiver_UnnaturalCorpseSkip.TryGetCellAlongPath")));
        }

        int closures = 0;
        foreach (Type nested in typeof(JobGiver_UnnaturalCorpseSkip).GetNestedTypes(BindingFlags.NonPublic))
        {
            foreach (MethodInfo method in nested.GetMethods(Declared))
            {
                if (!method.IsGenericMethodDefinition && method.GetMethodBody() != null && Reads(method))
                {
                    targets.Add(method);
                    closures++;
                }
            }
        }

        if (closures == 0)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_LoweredPatch_Missing", ULS_LogLocate.VanillaSite("JobGiver_UnnaturalCorpseSkip.TryGetNearbySkipCell", ULS_LogText.Fragment("ULS_Log_Frag_LoweredPatch_ReadSite", "Thing.SpawnedParentOrMe"))));
        }

        return targets;
    }

    private static bool Reads(MethodInfo method)
    {
        foreach (KeyValuePair<OpCode, object> instruction in PatchProcessor.ReadMethodBody(method))
        {
            if (Equals(instruction.Value, SpawnedParentOrMeGetter))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        int replaced = 0;
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(SpawnedParentOrMeGetter))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = Replacement;
                replaced++;
            }

            yield return instruction;
        }

        if (replaced == 0)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_LoweredPatch_Missing",
                ULS_LogLocate.VanillaSite(original.DeclaringType?.FullName + "." + original.Name, ULS_LogText.Fragment("ULS_Log_Frag_LoweredPatch_CallSite", "Thing.SpawnedParentOrMe"))));
        }
    }
}
