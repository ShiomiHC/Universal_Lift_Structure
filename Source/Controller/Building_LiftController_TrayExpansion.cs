using System.Text;

namespace Universal_Lift_Structure;

public sealed class ULS_TrayExpansionExtension : DefModExtension
{
    public ThingDef material;
    public int countPerLayer;
    public float baseWork;
    public float workIncrement;

    internal float WorkForLayer(int layer) => baseWork + (layer - 2) * workIncrement;

    internal int CountForLayers(int layers) => (layers - 1) * countPerLayer;
}

internal sealed class ULS_TrayWorkOrder : IExposable
{
    internal int tray;

    internal int id;

    public void ExposeData()
    {
        Scribe_Values.Look(ref tray, "tray", -1);
        Scribe_Values.Look(ref id, "id", 0);
    }
}

public partial class Building_LiftController
{
    private List<ULS_TrayWorkOrder> trayExpandQueue = new();
    private int trayExpandDelivered;
    private float trayExpandWorkDone;
    private int trayWorkOrderNextId;

    internal ULS_TrayExpansionExtension TrayExpansionCost => def.GetModExtension<ULS_TrayExpansionExtension>() ??
        throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_TrayExpansion_MissingExtension", def.defName));
    internal bool HasTrayExpansion => trayExpandQueue.Count != 0;
    internal int TrayExpandDelivered => trayExpandDelivered;
    internal int TrayExpandHead => HasTrayExpansion ? trayExpandQueue[0].tray : -1;
    internal int TrayExpandHeadId => HasTrayExpansion ? trayExpandQueue[0].id : -1;
    internal ULS_ReadOnlyListView<ULS_TrayWorkOrder> TrayExpandOrders => new(trayExpandQueue);
    internal int TrayMaterialMissing => HasTrayExpansion
        ? Math.Max(0, TrayExpansionCost.countPerLayer - trayExpandDelivered) : 0;
    internal float TrayExpandWork => TrayExpansionCost.WorkForLayer(TrayLayers + 1);
    internal float TrayWorkProgress => Math.Min(1f, trayExpandWorkDone / TrayExpandWork);
    internal bool HasTrayOrder(int tray) => trayExpandQueue.Exists(order => order.tray == tray);

    private void ExposeTrayExpansion()
    {
        Scribe_Collections.Look(ref trayRemovalQueue, "trayRemovalQueue", LookMode.Deep);
        Scribe_Values.Look(ref trayRemovalWorkDone, "trayRemovalWorkDone", 0f);
        Scribe_Collections.Look(ref trayExpandQueue, "trayExpandQueue", LookMode.Deep);
        Scribe_Values.Look(ref trayExpandDelivered, "trayExpandDelivered", 0);
        Scribe_Values.Look(ref trayExpandWorkDone, "trayExpandWorkDone", 0f);
        Scribe_Values.Look(ref trayWorkOrderNextId, "trayWorkOrderNextId", 0);
    }

    private void NormalizeTrayExpansionAfterLoad()
    {
        NormalizeTrayRemoval();
        trayExpandQueue ??= new();
        ULS_TrayWorkOrder head = trayExpandQueue.FirstOrDefault();
        HashSet<int> seen = new(trays);
        trayExpandQueue.RemoveAll(order =>
        {
            if (order != null && order.tray >= 0 && seen.Add(order.tray)) return false;
            ULS_LogText.Report("ULS_Log_Error_Save_TrayExpansion_OrderDropped", this,
                order?.tray.ToString() ?? "—", order?.id.ToString() ?? "—");
            return true;
        });

        int next = trayExpandQueue.Count == 0 ? 0 : trayExpandQueue.Max(order => order.id) + 1;
        if (trayWorkOrderNextId < next)
        {
            trayWorkOrderNextId = next;
            ULS_LogText.Report("ULS_Log_Warning_Save_TrayExpansion_NextId", this, next);
        }

        seen.Clear();
        foreach (var order in trayExpandQueue)
        {
            if (seen.Add(order.id)) continue;
            order.id = trayWorkOrderNextId++;
            ULS_LogText.Report("ULS_Log_Warning_Save_TrayExpansion_DuplicateId", this, order.tray, order.id);
        }

        if (!HasTrayExpansion || head != trayExpandQueue[0])
        {
            if (trayExpandDelivered != 0)
                ULS_LogText.Report("ULS_Log_Error_Save_TrayExpansion_LostMaterial", this, trayExpandDelivered);
            else if (trayExpandWorkDone != 0f)
                ULS_LogText.Report("ULS_Log_Warning_Save_TrayExpansion_WorkCleared", this);
            ResetTrayProgress();
        }
    }

    private void SyncTrayExpansion()
    {
        if (Spawned && GroupComp.IsRegistered(this)) GroupComp.TrayExpansion.Update(this);
    }

    internal void EnqueueTrayExpansion(int tray)
    {
        if (tray < 0) throw new ArgumentOutOfRangeException(nameof(tray));
        if (HasTray(tray) || HasTrayOrder(tray)) return;
        trayExpandQueue.Add(new ULS_TrayWorkOrder { tray = tray, id = trayWorkOrderNextId++ });
        if (trayExpandQueue.Count == 1) SyncTrayExpansion();
    }

    internal int DepositTrayMaterial(int count)
    {
        int accepted = Math.Clamp(count, 0, TrayMaterialMissing);
        trayExpandDelivered += accepted;
        return accepted;
    }

    internal bool DoTrayExpandWork(float amount)
    {
        if (HasTrayRemoval || !HasTrayExpansion || TrayMaterialMissing > 0) return false;
        trayExpandWorkDone += amount;
        if (trayExpandWorkDone < TrayExpandWork) return false;
        int tray = TrayExpandHead;
        RemoveTrayOrder(0);
        AddTray(tray);
        return true;
    }

    private int ResetTrayProgress()
    {
        int delivered = trayExpandDelivered;
        trayExpandDelivered = 0;
        trayExpandWorkDone = 0f;
        return delivered;
    }

    private int RemoveTrayOrder(int index)
    {
        trayExpandQueue.RemoveAt(index);
        if (!HasTrayExpansion) SyncTrayExpansion();
        return index == 0 ? ResetTrayProgress() : 0;
    }

    internal void FailTrayExpansion() => PlaceTrayRefund(Map, Position, FailedRefund(ResetTrayProgress()));

    internal void CancelTrayExpansion(int tray)
    {
        int index = trayExpandQueue.FindIndex(order => order.tray == tray);
        if (index >= 0) PlaceTrayRefund(Map, Position, RemoveTrayOrder(index));
    }

    private int TakeTrayMaterials()
    {
        trayExpandQueue.Clear();
        SyncTrayExpansion();
        return ResetTrayProgress();
    }

    internal void RemapTrayExpansion(Func<int, int> mapTray)
    {
        foreach (var order in trayRemovalQueue) order.tray = mapTray(order.tray);
        foreach (var order in trayExpandQueue) order.tray = mapTray(order.tray);
    }

    private void TransferTrayExpansionTo(Building_LiftController target)
    {
        target.trayRemovalQueue = trayRemovalQueue;
        target.trayRemovalWorkDone = trayRemovalWorkDone;
        trayRemovalQueue = new();
        trayRemovalWorkDone = 0f;
        target.trayExpandQueue = trayExpandQueue;
        target.trayExpandDelivered = trayExpandDelivered;
        target.trayExpandWorkDone = trayExpandWorkDone;
        target.trayWorkOrderNextId = trayWorkOrderNextId;
        trayExpandQueue = new();
        ResetTrayProgress();
        SyncTrayExpansion();
    }

    private static int FailedRefund(int count) => count > 0 ? Math.Max(1, GenMath.RoundRandom(count * 0.5f)) : 0;

    private int TrayRefund(DestroyMode mode, int delivered)
    {
        if (Current.ProgramState != ProgramState.Playing && mode != DestroyMode.Refund) return 0;
        int built = TrayLayers > 1 ? TrayExpansionCost.CountForLayers(TrayLayers) : 0;
        if (built == 0 && delivered == 0) return 0;
        return mode switch
        {
            DestroyMode.Deconstruct => delivered + Math.Min(built, GenMath.RoundRandom(built * def.resourcesFractionWhenDeconstructed)),
            DestroyMode.KillFinalize => GenMath.RoundRandom(delivered * 0.25f) +
                (def.leaveResourcesWhenKilled ? GenMath.RoundRandom(built * 0.25f) : 0),
            DestroyMode.Cancel or DestroyMode.Refund => delivered + built,
            DestroyMode.FailConstruction => FailedRefund(delivered) + FailedRefund(built),
            _ => 0
        };
    }

    public override void Notify_MinifiedThingAboutToBeDestroyed(DestroyMode mode)
    {
        base.Notify_MinifiedThingAboutToBeDestroyed(mode);
        if (ParentHolder is MinifiedThing { Spawned: true } && mode is DestroyMode.Deconstruct or DestroyMode.KillFinalize)
            PlaceTrayRefund(MapHeld, PositionHeld, TrayRefund(mode, 0), mode);
    }

    private void PlaceTrayRefund(Map map, IntVec3 cell, int count, DestroyMode mode = DestroyMode.Cancel)
    {
        if (count == 0) return;
        ThingDef material = TrayExpansionCost.material;
        int lost = 0;
        while (count > 0)
        {
            Thing stack = ThingMaker.MakeThing(material);
            stack.stackCount = Math.Min(count, material.stackLimit);
            count -= stack.stackCount;
            if (mode == DestroyMode.KillFinalize && !map.areaManager.Home[cell]) stack.SetForbidden(true, false);
            if (!GenPlace.TryPlaceThing(stack, cell, map, ThingPlaceMode.Near))
            {
                lost += stack.stackCount;
                stack.Destroy();
            }
        }
        if (lost > 0) ULS_LogText.Report("ULS_Log_Error_Loss_TrayExpansion_RefundLost", this, lost);
    }

    private void AppendTrayInspectLines(StringBuilder sb)
    {
        if (ULS_GroupTrays.TryGetState(Map, controllerGroupId, out var state) && state.trays.Count > 1)
        {
            AppendInspectLine(sb, "ULS_Inspect_Tray_Current".Translate(GroupComp.TrayName(controllerGroupId, CurrentTray) ?? (CurrentTray + 1).ToString()));
            if (TrayLayers < state.trays.Count)
                AppendInspectLine(sb, "ULS_Inspect_Tray_Available".Translate(TrayLayers, state.trays.Count));
        }
        if (!Spawned) return;
        if (HasTrayRemoval)
        {
            AppendInspectLine(sb, ULS_GroupTrayExpansion.BlockReason(this) == ULS_TrayExpandObstacle.NoReach
                ? "ULS_Inspect_Removal_NoReach".Translate()
                : "ULS_Inspect_Removal_Work".Translate(TrayRemovalProgress.ToStringPercent()));
            return;
        }
        if (!HasTrayExpansion) return;
        AppendInspectLine(sb, ULS_GroupTrayExpansion.BlockReason(this) switch
        {
            ULS_TrayExpandObstacle.NoReach => "ULS_Inspect_Expansion_NoReach".Translate(),
            ULS_TrayExpandObstacle.NoMaterial => "ULS_Inspect_Expansion_NoMaterial".Translate(),
            _ when TrayMaterialMissing > 0 => "ULS_Inspect_Expansion_Material".Translate(trayExpandDelivered,
                TrayExpansionCost.countPerLayer, TrayExpansionCost.material.label),
            _ => "ULS_Inspect_Expansion_Work".Translate(TrayWorkProgress.ToStringPercent())
        });
    }
}
