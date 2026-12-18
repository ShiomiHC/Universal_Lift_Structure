using Verse.AI;

namespace Universal_Lift_Structure;

[DefOf]
public static class ULS_TrayExpansionDefOf
{
    public static ResearchProjectDef ULS_MultiTray;
    public static ReservationLayerDef ULS_TrayExpansion;
    public static WorkGiverDef ULS_ExpandTray;

    static ULS_TrayExpansionDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(ULS_TrayExpansionDefOf));
}

internal enum ULS_TrayExpandBlock { None, NoGroup, ResearchMissing, TrayNotReady, MaxTrays, NothingToFill }
internal enum ULS_TrayExpandObstacle { None, NoMaterial, NoReach }

internal sealed class ULS_TrayExpandPlan
{
    internal readonly int tray;
    internal readonly List<Building_LiftController> members = new();
    internal int Count => members.Count;
    internal int? perController;
    internal int total;

    internal ULS_TrayExpandPlan(int tray, List<Building_LiftController> group)
    {
        this.tray = tray;
        foreach (var member in group)
        {
            if (member.HasTray(tray) || member.HasTrayOrder(tray)) continue;
            int count = member.TrayExpansionCost.countPerLayer;
            if (Count == 0) perController = count;
            else if (perController != count) perController = null;
            total += count;
            members.Add(member);
        }
    }
}

internal sealed class ULS_TrayStats(int tray, int total)
{
    internal readonly int tray = tray;
    internal readonly int total = total;
    internal int owned, ordered, delivered, required, noMaterial, noReach;
    internal int Missing => total - owned;
    internal int Unordered => Missing - ordered;
    internal bool Ready => Missing == 0;
    internal bool Warning => Unordered > 0 || noMaterial + noReach > 0;
}

internal static class ULS_GroupTrayExpansion
{
    private static List<Building_LiftController> Members(Map map, int groupId)
    {
        List<Building_LiftController> members = new();
        if (map?.GetComponent<ULS_ControllerGroupMapComponent>() is { } groups)
            ULS_GroupTrays.CollectMembers(map, groups, groupId, members);
        return members;
    }

    internal static ULS_TrayExpandBlock EvaluateNewTray(Map map, int groupId, out ULS_TrayExpandPlan plan) =>
        Evaluate(map, groupId, null, out plan);

    internal static ULS_TrayExpandBlock EvaluateFill(Map map, int groupId, int tray, out ULS_TrayExpandPlan plan) =>
        Evaluate(map, groupId, tray, out plan);

    private static ULS_TrayExpandBlock Evaluate(Map map, int groupId, int? fill, out ULS_TrayExpandPlan plan)
    {
        plan = null;
        var group = Members(map, groupId);
        if (group.Count == 0) return ULS_TrayExpandBlock.NoGroup;
        if (!DebugSettings.godMode && !ULS_TrayExpansionDefOf.ULS_MultiTray.IsFinished)
            return ULS_TrayExpandBlock.ResearchMissing;
        var state = ULS_GroupTrays.Build(group);
        if (fill is int tray)
        {
            if (!state.Contains(tray) || state.removing.ContainsKey(tray) || state.IsReady(tray)) return ULS_TrayExpandBlock.NothingToFill;
        }
        else
        {
            if (state.NeedsFill) return ULS_TrayExpandBlock.TrayNotReady;
            if (state.trays.Count >= ULS_GroupTrays.MaxTrays) return ULS_TrayExpandBlock.MaxTrays;
        }

        var candidate = new ULS_TrayExpandPlan(fill ?? ULS_GroupTrays.NextFreeTray(map, groupId), group);
        if (candidate.Count == 0) return ULS_TrayExpandBlock.NothingToFill;
        plan = candidate;
        return ULS_TrayExpandBlock.None;
    }

    internal static ULS_TrayExpandBlock OrderNewTray(Map map, int groupId) =>
        Order(EvaluateNewTray(map, groupId, out var plan), plan);

    internal static ULS_TrayExpandBlock OrderFill(Map map, int groupId, int tray) =>
        Order(EvaluateFill(map, groupId, tray, out var plan), plan);

    private static ULS_TrayExpandBlock Order(ULS_TrayExpandBlock block, ULS_TrayExpandPlan plan)
    {
        if (block != ULS_TrayExpandBlock.None) return block;
        var first = plan.members[0];
        if (ULS_GroupTrays.TryGetState(first.Map, first.ControllerGroupId, out var state))
            ULS_GroupTrays.PrepareNewTray(first.Map, first.ControllerGroupId, state, plan.tray);
        foreach (var member in plan.members) member.EnqueueTrayExpansion(plan.tray);
        return ULS_TrayExpandBlock.None;
    }

    internal static void Cancel(Map map, int groupId, int tray)
    {
        foreach (var member in Members(map, groupId)) member.CancelTrayExpansion(tray);
    }

    internal static void CollectTrayStats(Map map, int groupId, List<ULS_TrayStats> outStats)
    {
        outStats.Clear();
        var members = Members(map, groupId);
        if (members.Count == 0) return;
        foreach (int tray in ULS_GroupTrays.Build(members).display) outStats.Add(new(tray, members.Count));
        var byTray = outStats.ToDictionary(s => s.tray);
        foreach (var member in members)
        {
            foreach (int tray in member.Trays) byTray[tray].owned++;
            foreach (var order in member.TrayExpandOrders)
            {
                var stats = byTray[order.tray];
                stats.ordered++;
                stats.required += member.TrayExpansionCost.countPerLayer;
                if (order.tray != member.TrayExpandHead) continue;
                stats.delivered += member.TrayExpandDelivered;
                switch (BlockReason(member))
                {
                    case ULS_TrayExpandObstacle.NoMaterial: stats.noMaterial++; break;
                    case ULS_TrayExpandObstacle.NoReach: stats.noReach++; break;
                }
            }
        }
    }

    internal static ULS_TrayExpandObstacle BlockReason(Building_LiftController controller)
    {
        if ((!controller.HasTrayExpansion && !controller.HasTrayRemoval) || !controller.Spawned) return ULS_TrayExpandObstacle.None;
        var registry = controller.Map.GetComponent<ULS_ControllerGroupMapComponent>().TrayExpansion;
        return registry.Unreachable(controller) ? ULS_TrayExpandObstacle.NoReach :
            controller.HasTrayRemoval ? ULS_TrayExpandObstacle.None : MaterialObstacle(controller);
    }

    internal static bool NoBuilderCanReach(Building_LiftController controller)
    {
        Map map = controller.Map;
        var pawns = map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
        bool hasBuilder = false;
        foreach (Pawn pawn in pawns)
        {
            if (pawn.workSettings is not { EverWork: true } || pawn.WorkTypeIsDisabled(WorkTypeDefOf.Construction)) continue;
            hasBuilder = true;
            if (RCellFinder.TryFindGoodAdjacentSpotToTouch(pawn, controller, out _)) return false;
        }
        return hasBuilder;
    }

    private static ULS_TrayExpandObstacle MaterialObstacle(Building_LiftController controller) =>
        controller.TrayMaterialMissing > 0 && controller.Map.GetComponent<ULS_ControllerGroupMapComponent>()
            .TrayExpansion.Available(controller) < controller.TrayMaterialMissing
            ? ULS_TrayExpandObstacle.NoMaterial : ULS_TrayExpandObstacle.None;
}

internal sealed class ULS_TrayExpansionRegistry
{
    internal readonly HashSet<Building_LiftController> Candidates = new();
    private readonly Dictionary<ThingDef, int> totals = new();
    private readonly Dictionary<Building_LiftController, int> carried = new();
    private readonly HashSet<(Pawn, ThingDef, bool, District)> failed = new();
    private int materialTick = -1;

    private int materialFrame = -1;
    private int searchTick = -1;

    private sealed class ReachEntry(int id)
    {
        internal readonly ULS_RefreshGate gate = new(id);
        internal int frame = -1;
        internal bool blocked;
    }

    private readonly Dictionary<Building_LiftController, ReachEntry> reach = new();

    internal void Update(Building_LiftController controller)
    {
        if (!controller.HasTrayExpansion && !controller.HasTrayRemoval) Remove(controller);
        else if (Candidates.Add(controller)) reach.Add(controller, new(controller.thingIDNumber));
    }

    internal void Remove(Building_LiftController controller)
    {
        Candidates.Remove(controller);
        reach.Remove(controller);
    }

    internal void Trim(IEnumerable<Building_LiftController> registered)
    {
        Candidates.IntersectWith(registered);
        foreach (var controller in reach.Keys)
            if (!Candidates.Contains(controller)) reach.Remove(controller);
        totals.Clear();
        carried.Clear();
        failed.Clear();
        materialTick = materialFrame = searchTick = -1;
    }

    internal void ExpireReach(int? groupId = null)
    {
        foreach (var (controller, entry) in reach)
            if (groupId == null || controller.ControllerGroupId == groupId) entry.gate.Expire();
    }

    internal bool Unreachable(Building_LiftController controller)
    {
        if (!reach.TryGetValue(controller, out var entry)) return ULS_GroupTrayExpansion.NoBuilderCanReach(controller);
        int frame = RealTime.frameCount;
        if (entry.frame != frame && entry.frame != frame - 1) entry.gate.Expire();
        entry.frame = frame;
        if (entry.gate.Due(false)) entry.blocked = ULS_GroupTrayExpansion.NoBuilderCanReach(controller);
        return entry.blocked;
    }

    internal int Available(Building_LiftController controller)
    {
        Map map = controller.Map;
        if (materialTick != Find.TickManager.TicksGame || materialFrame != RealTime.frameCount)
        {
            materialTick = Find.TickManager.TicksGame;
            materialFrame = RealTime.frameCount;
            totals.Clear();
            carried.Clear();
            foreach (Pawn pawn in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
            {
                if (pawn.CurJobDef == ULS_JobDefOf.ULS_ExpandTray && pawn.CurJob.targetA.Thing is Building_LiftController target &&
                    pawn.carryTracker.CarriedThing is { } stack && stack.def == target.TrayExpansionCost.material)
                    carried[target] = carried.GetValueOrDefault(target) + stack.stackCount;
            }
        }
        ThingDef material = controller.TrayExpansionCost.material;
        if (!totals.TryGetValue(material, out int total))
        {
            foreach (Thing stack in map.listerThings.ThingsOfDef(material))
            {
                if (stack.Spawned && !stack.Fogged() && !stack.IsForbidden(Faction.OfPlayer)) total += stack.stackCount;
            }
            totals.Add(material, total);
        }
        return total + carried.GetValueOrDefault(controller);
    }

    internal List<Thing> FindMaterials(Pawn pawn, ThingDef material, int missing, bool forced, IntVec3 spot)
    {
        if (!pawn.Map.itemAvailability.ThingsAvailableAnywhere(material, missing, pawn) ||
            spot.GetRegion(pawn.Map) is not { } region) return null;
        if (searchTick != Find.TickManager.TicksGame)
        {
            searchTick = Find.TickManager.TicksGame;
            failed.Clear();
        }
        var key = (pawn, material, forced, region.District);
        if (failed.Contains(key)) return null;
        var stacks = RefuelWorkGiverUtility.FindEnoughReservableThings(pawn, spot, new IntRange(1, missing), t => t.def == material);
        if (stacks == null) failed.Add(key);
        return stacks;
    }
}
