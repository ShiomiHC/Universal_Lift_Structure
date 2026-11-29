using System.Reflection;
using System.Reflection.Emit;
using Verse.AI;

namespace Universal_Lift_Structure;

internal static class ULS_DoorwayReaderPatching
{
    internal readonly struct Swap
    {
        public readonly MethodInfo from;
        public readonly MethodInfo to;
        public readonly int hits;

        public Swap(MethodInfo from, MethodInfo to, int hits)
        {
            this.from = from;
            this.to = to;
            this.hits = hits;
        }
    }

    internal sealed class Reader
    {
        public readonly Type host;
        public readonly string label;
        public readonly string method;
        public readonly Swap[] swaps;
        public readonly int bodies;
        public bool presentation;
        public MethodBase[] found = Array.Empty<MethodBase>();

        public Reader(Type host, string label, string method, params Swap[] swaps)
            : this(host, label, method, 1, swaps)
        {
        }

        public Reader(Type host, string label, string method, int bodies, params Swap[] swaps)
        {
            this.host = host;
            this.label = label;
            this.method = method;
            this.bodies = bodies;
            this.swaps = swaps;
        }
    }

    private static Reader[] readers;

    internal static Reader[] Readers => readers ??= BuildReaders();

    private static Func<Room, bool> vanillaVacuumVisible;

    private static Reader[] BuildReaders()
    {
        MethodInfo regionGetter = AccessTools.PropertyGetter(typeof(Region), nameof(Region.IsDoorway));
        MethodInfo districtGetter = AccessTools.PropertyGetter(typeof(District), nameof(District.IsDoorway));
        MethodInfo roomGetter = AccessTools.PropertyGetter(typeof(Room), nameof(Room.IsDoorway));
        MethodInfo counts = AccessTools.DeclaredMethod(typeof(RegionTraverser), nameof(RegionTraverser.ShouldCountRegion));
        MethodInfo overlay = AccessTools.DeclaredMethod(typeof(VacuumComponent), "RoomVacuumVisible", new[] { typeof(Room) });
        vanillaVacuumVisible = overlay == null ? null : AccessTools.MethodDelegate<Func<Room, bool>>(overlay);

        Type bfsWorker = AccessTools.Inner(typeof(RegionTraverser), "BFSWorker");

        Swap InRegion(int hits = 1) => new Swap(regionGetter, Shape(typeof(Region)), hits);
        Swap InDistrict() => new Swap(districtGetter, Shape(typeof(District)), 1);
        Swap InRoom(int hits = 1) => new Swap(roomGetter, Shape(typeof(Room)), hits);
        Swap InCount() => new Swap(counts,
            AccessTools.DeclaredMethod(typeof(ULS_DoorwayShape), nameof(ULS_DoorwayShape.CountsTowardSearch)), 1);
        Swap InOverlay() => new Swap(overlay,
            AccessTools.DeclaredMethod(typeof(ULS_DoorwayReaderPatching), nameof(VacuumVisible)), 1);

        return new[]
        {
            Of<JobGiver_SeekSafeTemperature>(nameof(JobGiver_SeekSafeTemperature.ClosestRegionWithinTemperatureRange), InRegion()),
            Of<JobGiver_FindOxygen>("ClosestOxygenatedRegion", InRegion()),
            Of<JobGiver_SeekAllowedArea>("TryGiveJob", InRegion()),
            Of(typeof(CellFinderLoose), nameof(CellFinderLoose.GetFleeDestToolUser), InRegion()),
            Of(typeof(GravshipUtility), nameof(GravshipUtility.TryFindSpotOnGravship), InRegion()),
            Of(typeof(GravshipUtility), nameof(GravshipUtility.TryFindSpotOffGravship), InRegion()),
            Of(typeof(RCellFinder), nameof(RCellFinder.TryFindRandomSpotJustOutsideColony), InDistrict()),
            new Reader(bfsWorker, "Verse.RegionTraverser+BFSWorker", "BreadthFirstTraverseWork", InCount()),
            Of<RegionProcessorClosestThingReachable>("RegionProcessor", InCount(), InRegion()),
            Of<Room>(nameof(Room.Notify_ContainedThingSpawnedOrDespawned), InRoom(), InRegion()),
            Of(typeof(BeautyUtility), nameof(BeautyUtility.FillBeautyRelevantCells), InRoom()),
            Of<Need_RoomSize>(nameof(Need_RoomSize.SpacePerceptibleNow), InRoom()),
            Of(typeof(IdeoUtility), "GetJoinedRooms", InRoom()),
            Of<Pawn_StyleObserverTracker>(nameof(Pawn_StyleObserverTracker.StyleObserverTickInterval), InRoom()),
            Of(typeof(WanderRoomUtility), nameof(WanderRoomUtility.IsValidWanderDest), InRoom()),
            Of(typeof(MutantUtility), nameof(MutantUtility.CanResurrectAsShambler), InRoom()),
            Of<Alert_AnimalFilth>("CalculateTargets", InRoom()),
            Of<CompSentryDrone>("GetAdjacentRooms", InRegion()),
            Of<Building_GravEngine>(nameof(Building_GravEngine.GetOrbitalWarnings), InRoom()),
            Of<Room>("get_Vacuum", InRoom()),
            Of<VacuumComponent>("ExchangeRoomVacuum", InRoom()),
            Presentation(Of<VacuumComponent>("RegenerateVacuumOverlay", InOverlay())),
            Presentation(Of<VacuumComponent>("UpdateVacuumOverlay", InOverlay())),
            Of<RoomTempTracker>(nameof(RoomTempTracker.EqualizeTemperature), InRoom(2)),
        };
    }

    internal static Reader Of<T>(string method, params Swap[] swaps) => Of(typeof(T), method, swaps);

    internal static Reader Of(Type host, string method, params Swap[] swaps) =>
        new Reader(host, host.FullName, method, swaps);

    internal static Reader Presentation(Reader reader)
    {
        reader.presentation = true;
        return reader;
    }

    internal static IEnumerable<Reader> ReadersOf(Reader[] readers, bool presentation) =>
        readers.Where(reader => reader.presentation == presentation);

    private static MethodInfo Shape(Type argument) =>
        AccessTools.DeclaredMethod(typeof(ULS_DoorwayShape), nameof(ULS_DoorwayShape.IsDoorway), new[] { argument });

    internal static ULS_LogText.Part Resolve(Reader reader)
    {
        reader.found = Array.Empty<MethodBase>();
        if (reader.host == null || reader.swaps.Any(swap => swap.from == null || swap.to == null))
        {
            return ULS_LogLocate.VanillaMember(reader.label + "." + reader.method);
        }

        int[] total = new int[reader.swaps.Length];
        var hosts = new List<MethodBase>();
        foreach (MethodBase candidate in Bodies(reader.host, reader.method))
        {
            bool hit = false;
            foreach (CodeInstruction ins in PatchProcessor.GetOriginalInstructions(candidate))
            {
                for (int i = 0; i < reader.swaps.Length; i++)
                {
                    if (ins.Calls(reader.swaps[i].from))
                    {
                        total[i]++;
                        hit = true;
                    }
                }
            }

            if (hit)
            {
                hosts.Add(candidate);
            }
        }

        for (int i = 0; i < reader.swaps.Length; i++)
        {
            if (hosts.Count != reader.bodies || total[i] != reader.swaps[i].hits)
            {
                return ULS_LogLocate.Site(ULS_LogLocate.Vanilla, reader.label + "." + reader.method,
                    ULS_LogText.Fragment("ULS_Log_Frag_PortalDoor_ReaderHits", reader.swaps[i].from.Name));
            }
        }

        reader.found = hosts.ToArray();
        return null;
    }

    private static IEnumerable<MethodBase> Bodies(Type host, string method)
    {
        string mark = "<" + method + ">";
        foreach (MethodInfo own in AccessTools.GetDeclaredMethods(host))
        {
            if ((own.Name == method || own.Name.StartsWith(mark)) && Readable(own))
            {
                yield return own;
            }
        }

        foreach (Type nested in AccessTools.InnerTypes(host))
        {
            bool machine = nested.Name.StartsWith(mark);
            foreach (MethodInfo inner in AccessTools.GetDeclaredMethods(nested))
            {
                if ((machine || inner.Name.StartsWith(mark)) && Readable(inner))
                {
                    yield return inner;
                }
            }
        }
    }

    private static bool Readable(MethodInfo method) =>
        !method.ContainsGenericParameters && method.GetMethodBody() != null;

    internal static List<ULS_LogText.Part> ResolveAll(IEnumerable<Reader> readers) =>
        readers.Select(Resolve).Where(failure => failure != null).ToList();

    internal static IEnumerable<MethodBase> TargetsOf(IEnumerable<Reader> readers) =>
        readers.SelectMany(reader => reader.found);

    internal static Reader ReaderOf(Reader[] readers, MethodBase body)
    {
        foreach (Reader reader in readers)
        {
            if (Array.IndexOf(reader.found, body) >= 0)
            {
                return reader;
            }
        }

        throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_PortalDoor_ReaderUnregistered",
            body.DeclaringType?.FullName + "." + body.Name));
    }

    internal static IEnumerable<CodeInstruction> Rewrite(
        IEnumerable<CodeInstruction> instructions, Reader[] readers, MethodBase body)
    {
        Reader reader = ReaderOf(readers, body);
        foreach (CodeInstruction ins in instructions)
        {
            foreach (Swap swap in reader.swaps)
            {
                if (ins.Calls(swap.from))
                {
                    ins.opcode = OpCodes.Call;
                    ins.operand = swap.to;
                    break;
                }
            }

            yield return ins;
        }
    }

    internal static bool VacuumVisible(Room room)
    {
        return vanillaVacuumVisible(room) &&
               (!ULS_PassageRules.TryGetPortalPassage(room.FirstRegion, out ULS_CellPassage passage) ||
                passage.PhysicallyOpen);
    }
}


[HarmonyPatch]
public static class Patch_DoorwayReaders
{
    public static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        foreach (ULS_LogText.Part failure in ULS_DoorwayReaderPatching.ResolveAll(
                     ULS_DoorwayReaderPatching.ReadersOf(ULS_DoorwayReaderPatching.Readers, presentation: false)))
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_PortalDoor_ReaderPatchMissing", failure);
        }

        return TargetMethods().Any();
    }

    public static IEnumerable<MethodBase> TargetMethods() =>
        ULS_DoorwayReaderPatching.TargetsOf(
            ULS_DoorwayReaderPatching.ReadersOf(ULS_DoorwayReaderPatching.Readers, presentation: false));

    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original) =>
        ULS_DoorwayReaderPatching.Rewrite(instructions, ULS_DoorwayReaderPatching.Readers, original);
}


[ULS_PresentationPatch(staticAppearance: true)]
[HarmonyPatch]
public static class Patch_DoorwayVacuumOverlay
{
    public static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        foreach (ULS_LogText.Part failure in ULS_DoorwayReaderPatching.ResolveAll(
                     ULS_DoorwayReaderPatching.ReadersOf(ULS_DoorwayReaderPatching.Readers, presentation: true)))
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PortalDoor_ReaderPatchMissingPresentation", failure);
        }

        return TargetMethods().Any();
    }

    public static IEnumerable<MethodBase> TargetMethods() =>
        ULS_DoorwayReaderPatching.TargetsOf(
            ULS_DoorwayReaderPatching.ReadersOf(ULS_DoorwayReaderPatching.Readers, presentation: true));

    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original) =>
        ULS_DoorwayReaderPatching.Rewrite(instructions, ULS_DoorwayReaderPatching.Readers, original);
}
