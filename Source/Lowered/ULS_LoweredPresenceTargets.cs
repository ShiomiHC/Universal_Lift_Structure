using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;

using RimWorld.QuestGen;
using Verse.AI;

namespace Universal_Lift_Structure;

internal static class ULS_LoweredPresenceTargets
{
    private static readonly Type[] FamilyRoots = { typeof(QuestPart), typeof(QuestNode), typeof(ChoiceLetter) };

    private static readonly MethodInfo SpawnedOrAnyParentSpawnedGetter =
        AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.SpawnedOrAnyParentSpawned));

    internal static double ScanMilliseconds;
    internal static int ExplicitCount;
    internal static int FamilyCount;
    internal static double PatchMilliseconds;

    internal static Stopwatch PatchClock;

    internal static IEnumerable<MethodBase> All()
    {
        Stopwatch scan = Stopwatch.StartNew();
        List<MethodBase> result = Explicit();
        ExplicitCount = result.Count;
        HashSet<MethodBase> seen = new HashSet<MethodBase>(result);
        foreach (MethodBase method in ScanFamilies())
        {
            if (seen.Add(method))
            {
                result.Add(method);
            }
        }

        FamilyCount = result.Count - ExplicitCount;
        ScanMilliseconds = scan.Elapsed.TotalMilliseconds;
        PatchClock = Stopwatch.StartNew();
        return result;
    }

    private static List<MethodBase> Explicit()
    {
        List<MethodBase> list = new List<MethodBase>
        {
            AccessTools.PropertyGetter(typeof(Need), "IsPawnInteractableOrVisible"),
            AccessTools.PropertyGetter(typeof(CompHoldingPlatformTarget), nameof(CompHoldingPlatformTarget.CurrentlyHeldOnPlatform)),
            AccessTools.Method(typeof(CompHoldingPlatformTarget), nameof(CompHoldingPlatformTarget.CompTick)),
            AccessTools.Method(typeof(Pawn_GuestTracker), "Notify_PawnUndowned"),
            AccessTools.Method(typeof(Hediff_CubeInterest), nameof(Hediff_CubeInterest.TickInterval)),
            AccessTools.Method(typeof(CompAssignableToPawn), nameof(CompAssignableToPawn.PostSwapMap)),
            AccessTools.Method(typeof(Hediff_CubeInterest), "UpdateSculptures"),
            AccessTools.Method(typeof(CompGoldenCube), "AnyPawnHasHediff"),
            AccessTools.PropertyGetter(typeof(MapPawns), nameof(MapPawns.AnyPawnBlockingMapRemoval)),
            AccessTools.Method(typeof(CompTransporter), nameof(CompTransporter.PostExposeData)),
            AccessTools.PropertyGetter(typeof(CompCauseGameCondition), nameof(CompCauseGameCondition.MyTile)),
            AccessTools.Method(typeof(Hediff_MetalhorrorImplant), nameof(Hediff_MetalhorrorImplant.PostTickInterval)),
            AccessTools.Method(typeof(Hediff_MetalhorrorImplant), "Emerge"),
            AccessTools.Method(typeof(MetalhorrorUtility), nameof(MetalhorrorUtility.ShouldRandomEmerge)),
            AccessTools.Method(typeof(UnnaturalCorpseTracker), nameof(UnnaturalCorpseTracker.CorpseTick)),
            AccessTools.Method(typeof(UnnaturalCorpseTracker), "UpdateMentalBreak"),
            AccessTools.Method(typeof(UnnaturalCorpseTracker), "UpdateCorpseState"),
            AccessTools.Method(typeof(UnnaturalCorpseTracker), "AwakeningTick"),
            AccessTools.Method(typeof(UnnaturalCorpseTracker), "AwokenTick"),
            AccessTools.Method(typeof(AnomalyUtility), nameof(AnomalyUtility.TryGetNearbyUnseenCell)),
            AccessTools.Method(typeof(JobGiver_UnnaturalCorpseAttack), "TryGiveJob"),
            AccessTools.Method(typeof(HediffGiver_Hypothermia), nameof(HediffGiver_Hypothermia.OnIntervalPassed)),
            AccessTools.PropertyGetter(typeof(HediffComp_PsychicSuppression), nameof(HediffComp_PsychicSuppression.CompShouldRemove)),
            AccessTools.Method(typeof(ThoughtWorker_GameCondition), "CurrentStateInternal"),
            AccessTools.Method(typeof(ThoughtWorker_Precept_SpaceHabitat), "ShouldHaveThought"),
            AccessTools.Method(typeof(ConditionalStatAffecter_InSpace), nameof(ConditionalStatAffecter_InSpace.Applies)),
            AccessTools.Method(typeof(MentalBreakWorker), nameof(MentalBreakWorker.BreakCanOccur)),
            AccessTools.Method(typeof(SocialCardUtility), "DrawPawnRow"),
            AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(Selector), "SelectableObjectsUnderMouse")),
            AccessTools.Method(typeof(ReachabilityImmediate), nameof(ReachabilityImmediate.CanReachImmediate),
                new[] { typeof(IntVec3), typeof(LocalTargetInfo), typeof(Map), typeof(PathEndMode), typeof(Pawn) }),
        };

        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == null)
            {
                throw new InvalidOperationException(ULS_LogText.ThrowText(
                    "ULS_Log_Throw_Gameplay_LoweredPresence_TargetMissing", i));
            }
        }

        return list;
    }

    private static IEnumerable<MethodBase> ScanFamilies()
    {
        const BindingFlags Declared = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static
                                      | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (Type type in GenTypes.AllTypes)
        {
            if (type.ContainsGenericParameters || !InFamily(type))
            {
                continue;
            }

            foreach (MethodInfo method in type.GetMethods(Declared))
            {
                if (method.IsAbstract || method.IsGenericMethodDefinition || method.GetMethodBody() == null)
                {
                    continue;
                }

                if (ReadsSpawnedOrAnyParentSpawned(method))
                {
                    yield return method;
                }
            }
        }
    }

    private static bool InFamily(Type type)
    {
        for (Type t = type; t != null; t = t.DeclaringType)
        {
            for (int i = 0; i < FamilyRoots.Length; i++)
            {
                if (FamilyRoots[i].IsAssignableFrom(t))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool ReadsSpawnedOrAnyParentSpawned(MethodInfo method)
    {
        foreach (KeyValuePair<OpCode, object> instruction in PatchProcessor.ReadMethodBody(method))
        {
            if (Equals(instruction.Value, SpawnedOrAnyParentSpawnedGetter))
            {
                return true;
            }
        }

        return false;
    }
}
