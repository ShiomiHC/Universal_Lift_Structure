using System.Reflection;
using RimWorld.QuestGen;
using RimWorld.Utility;
using Verse.AI;
using static Universal_Lift_Structure.ULS_DoorwayReaderPatching;

namespace Universal_Lift_Structure;

internal static class ULS_CellDoorReaders
{
    private static Reader[] readers;

    internal static Reader[] Readers => readers ??= BuildReaders();

    private static Reader[] BuildReaders()
    {
        Type[] cell = { typeof(IntVec3), typeof(Map) };
        Type[] cellPawn = { typeof(IntVec3), typeof(Map), typeof(Pawn) };
        Type[] heat = { typeof(IntVec3), typeof(Map), typeof(float) };

        MethodInfo Vanilla(string name, Type[] args) => AccessTools.DeclaredMethod(typeof(GenGrid), name, args);
        MethodInfo Ours(string name, Type[] args) => AccessTools.DeclaredMethod(typeof(ULS_PortalCellReads), name, args);

        MethodInfo walkable = Vanilla(nameof(GenGrid.Walkable), cell);
        MethodInfo walkableBy = Vanilla(nameof(GenGrid.WalkableBy), cellPawn);
        MethodInfo getDoor = AccessTools.DeclaredMethod(typeof(GridsUtility), nameof(GridsUtility.GetDoor), cell);

        Swap Place(int hits = 1) => new Swap(walkable, Ours(nameof(ULS_PortalCellReads.Walkable), cell), hits);
        Swap PlaceBy() => new Swap(walkableBy, Ours(nameof(ULS_PortalCellReads.WalkableBy), cellPawn), 1);
        Swap PlaceByAny() => new Swap(Vanilla(nameof(GenGrid.WalkableByAny), cell),
            Ours(nameof(ULS_PortalCellReads.WalkableByAny), cell), 1);

        Swap Stay() => new Swap(walkable, Ours(nameof(ULS_PortalCellReads.StayWalkable), cell), 1);
        Swap StayBy(int hits) => new Swap(walkableBy, Ours(nameof(ULS_PortalCellReads.StayWalkableBy), cellPawn), hits);
        Swap StayFence() => new Swap(Vanilla(nameof(GenGrid.WalkableByFenceBlocked), cell),
            Ours(nameof(ULS_PortalCellReads.StayWalkableByFenceBlocked), cell), 1);

        Swap Pass() => new Swap(walkableBy, Ours(nameof(ULS_PortalCellReads.PassableBy), cellPawn), 1);

        Swap Door(int hits = 1) => new Swap(getDoor, Ours(nameof(ULS_PortalCellReads.DoorOrPortal), cell), hits);

        Swap Heat() => new Swap(AccessTools.DeclaredMethod(typeof(GenTemperature), nameof(GenTemperature.PushHeat), heat),
            Ours(nameof(ULS_PortalCellReads.PushFireHeat), heat), 1);

        return new[]
        {
            Of<Pawn_PathFollower>("PawnCanOccupy", PlaceBy()),
            Of<Pawn_PathFollower>("IsNextCellWalkable", PlaceBy()),
            Of(typeof(GenSpawn), nameof(GenSpawn.CanSpawnAt), Place()),
            Of(typeof(DropCellFinder), nameof(DropCellFinder.CanPhysicallyDropInto), Place()),
            Of(typeof(DropPodUtility), nameof(DropPodUtility.DropThingGroupsNear), Place()),
            Of<PawnsArrivalModeWorker_SpecificLocationDrop>("DropThingGroupsNear", Place()),
            Of(typeof(FilthMaker), nameof(FilthMaker.TryMakeFilth), PlaceByAny()),
            Of(typeof(GenLeaving), nameof(GenLeaving.DropFilthDueToDamage), Place()),
            Of<Explosion>("AffectCell", Place(2)),
            Of<Explosion>("AddCellsNeighbors", Place()),
            Of<CompAbilityEffect_PsychicSlaughter>("Apply", Place()),
            Of<CompFleshmassNucleus>("IsValidCell", Place()),
            Of<CompGoldenCube>("IsValidCell", Place()),
            Of<CompNociosphere>("IsValidCell", Place()),
            Of<CompNociosphere>("OnPassive", Place()),
            Of<JobGiver_NociosphereSkip>("IsValidTeleportCell", Place()),
            Of(typeof(AnomalyUtility), nameof(AnomalyUtility.IsValidUnseenCell), Place(), Door()),
            Of<CompSpawnerHives>("CanSpawnHiveAt", Place()),
            Of<IncidentWorker_DeepDrillInfestation>("TryExecuteWorker", Place()),
            Of(typeof(VoidAwakeningUtility), "SpawnMetalhorrorDefenders", Place()),
            Of<QuestPart_DistressCallAmbush>("Notify_QuestSignalReceived", Place()),
            Of<ITab_ContentsBooks>("DoRow", Place()),
            Of<ITab_ContentsOutfitStand>("DoRow", Place()),
            Of<Toils_Ingest>(nameof(Toils_Ingest.TryFindAdjacentIngestionPlaceSpot), Place()),
            Of(typeof(GenPath), "ShouldNotEnterCell", Place()),
            Of(typeof(GenAI), nameof(GenAI.RandomRaidDest), Place()),
            Of(typeof(SmoothableWallUtility), "IsBlocked", Place()),

            Of(typeof(CellFinder), nameof(CellFinder.TryFindBestPawnStandCell), StayBy(2)),
            Of<CompSpawner>(nameof(CompSpawner.TryFindSpawnCell), Stay()),
            Presentation(Of<AnimalPenBlueprintEnclosureCalculator>("PassCheck", StayFence())),

            Of(typeof(AttackTargetFinder), "FindBestReachableMeleeTarget", Pass()),
            Of(typeof(CellFinder), "GetAdjacentCardinalCellsForBestStandCell", Pass()),

            Of(typeof(RCellFinder), "CanWanderToCell", Door()),
            Across(typeof(MeditationUtility), nameof(MeditationUtility.AllMeditationSpotCandidates), 3, Door(3)),
            Of<JobGiver_AIWaitWithOverseer>("CanUseCell", Door()),
            Of<JobGiver_UnnaturalCorpseSkip>("ValidateCell", Door()),
            Of<LearningGiver_Floordrawing>("CanFloorDrawFrom", Door()),
            Of(typeof(SocialInteractionUtility), "TryGetAdjacentInteractionCell", Door()),
            Of(typeof(Toils_Interpersonal), nameof(Toils_Interpersonal.GotoInteractablePosition), Door()),
            Of<Building_Bed>("RemoveLeastDesirableInteractionCells", Door()),
            Of(typeof(ThingUtility), nameof(ThingUtility.InteractionCellWhenAt), Door(2)),
            Across(typeof(CommonRitualCellPredicates), ".cctor", 2, Door(2)),
            Of(typeof(TouchPathEndModeUtility), nameof(TouchPathEndModeUtility.IsCornerTouchAllowed_NewTemp), Door(2)),
            Of<WorkGiver_CleanFilth>("JobOnThing", Door()),
            Of(typeof(DoorUtility), "AlignQualityAgainst", Door()),
            Of<Fire>("DoComplexCalcs", Heat()),
        };
    }

    private static Reader Across(Type host, string method, int bodies, params Swap[] swaps) =>
        new Reader(host, host.FullName, method, bodies, swaps);
}


[HarmonyPatch]
public static class Patch_CellDoorReaders
{
    public static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        foreach (ULS_LogText.Part failure in ResolveAll(ReadersOf(ULS_CellDoorReaders.Readers, presentation: false)))
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_PortalDoor_ReaderPatchMissing", failure);
        }

        return TargetMethods().Any();
    }

    public static IEnumerable<MethodBase> TargetMethods() =>
        TargetsOf(ReadersOf(ULS_CellDoorReaders.Readers, presentation: false));

    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original) =>
        Rewrite(instructions, ULS_CellDoorReaders.Readers, original);
}


[ULS_PresentationPatch(staticAppearance: true)]
[HarmonyPatch]
public static class Patch_PenBlueprintPreview
{
    public static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        foreach (ULS_LogText.Part failure in ResolveAll(ReadersOf(ULS_CellDoorReaders.Readers, presentation: true)))
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PortalDoor_ReaderPatchMissingPresentation", failure);
        }

        return TargetMethods().Any();
    }

    public static IEnumerable<MethodBase> TargetMethods() =>
        TargetsOf(ReadersOf(ULS_CellDoorReaders.Readers, presentation: true));

    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original) =>
        Rewrite(instructions, ULS_CellDoorReaders.Readers, original);
}
