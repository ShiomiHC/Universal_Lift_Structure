namespace Universal_Lift_Structure;

internal sealed class ULS_LoweredSettlement
{
    private readonly ULS_ControllerGroupMapComponent owner;

    internal ULS_LoweredSettlement(ULS_ControllerGroupMapComponent owner)
    {
        this.owner = owner;
    }

    private readonly Dictionary<Building_LiftController, int> wakeByController =
        new Dictionary<Building_LiftController, int>();

    private readonly PriorityQueue<Building_LiftController, int> due =
        new PriorityQueue<Building_LiftController, int>();

    private readonly PriorityQueue<Building_LiftController, float> slotDue =
        new PriorityQueue<Building_LiftController, float>();

    private const int SlotWait = int.MaxValue;

    private readonly HashSet<Building_LiftController> selected = new HashSet<Building_LiftController>();

    private int lastTick = int.MinValue;

    [ULS_ScratchBuffer]
    private static readonly List<Building_LiftController> Scratch = new List<Building_LiftController>();

    private void Mark(Building_LiftController controller)
    {
        if (controller is { Spawned: true } && owner.IsRegistered(controller) &&
            !AddCandidate(controller))
        {
            Schedule(controller, Find.TickManager.TicksGame);
        }
    }

    internal bool AddCandidate(Building_LiftController controller)
    {
        if (wakeByController.ContainsKey(controller))
        {
            return false;
        }

        Schedule(controller, Find.TickManager.TicksGame);
        return true;
    }

    private void Schedule(Building_LiftController controller, int wakeTick)
    {
        wakeByController[controller] = wakeTick;
        due.Enqueue(controller, wakeTick);
    }

    internal void Clear()
    {
        wakeByController.Clear();
        due.Clear();
        slotDue.Clear();
    }

    private void Reschedule(Building_LiftController controller, int now)
    {
        int earliest = controller.LoweredSettleEarliestDueTick;
        if (earliest > now)
        {
            Schedule(controller, earliest);
            return;
        }

        wakeByController[controller] = SlotWait;
        slotDue.Enqueue(controller, controller.LoweredSettleSlotOpensAt);
    }

    internal void Remove(Building_LiftController controller)
    {
        wakeByController.Remove(controller);
    }

    internal void MarkAt(IntVec3 cell)
    {
        if (ULS_Utility.TryGetControllerAt(owner.map, cell, out Building_LiftController controller))
        {
            Mark(controller);
        }
    }

    internal void Tick()
    {
        int now = Find.TickManager.TicksGame;
        if (now < lastTick)
        {
            List<Building_LiftController> all = new List<Building_LiftController>(wakeByController.Keys);
            Clear();
            foreach (Building_LiftController controller in all)
            {
                Schedule(controller, now);
            }
        }

        lastTick = now;
        if (wakeByController.Count == 0)
        {
            return;
        }

        List<Building_LiftController> batch = Scratch;
        batch.Clear();
        selected.Clear();
        List<object> selectedObjects = Find.Selector.SelectedObjectsListForReading;
        for (int i = 0; i < selectedObjects.Count; i++)
        {
            if (selectedObjects[i] is Building_LiftController controller && wakeByController.ContainsKey(controller) &&
                selected.Add(controller))
            {
                batch.Add(controller);
            }
        }

        int selectedCount = batch.Count;
        while (due.TryPeek(out Building_LiftController controller, out int wake) && wake <= now)
        {
            due.Dequeue();
            if (!wakeByController.TryGetValue(controller, out int current) || current != wake)
            {
                continue;
            }

            if (selected.Contains(controller))
            {
                Schedule(controller, Math.Max(controller.LoweredSettleEarliestDueTick, now + 1));
                continue;
            }

            batch.Add(controller);
        }

        float realtime = Time.realtimeSinceStartup;
        while (slotDue.TryPeek(out Building_LiftController controller, out float opensAt) &&
               opensAt <= realtime)
        {
            slotDue.Dequeue();
            if (!wakeByController.TryGetValue(controller, out int current) || current != SlotWait)
            {
                continue;
            }

            if (selected.Contains(controller))
            {
                Schedule(controller, Math.Max(controller.LoweredSettleEarliestDueTick, now + 1));
                continue;
            }

            batch.Add(controller);
        }

        try
        {
            for (int i = 0; i < batch.Count; i++)
            {
                Building_LiftController controller = batch[i];
                if (!wakeByController.ContainsKey(controller))
                {
                    continue;
                }

                if (controller is not { Spawned: true } || !owner.IsRegistered(controller))
                {
                    wakeByController.Remove(controller);
                    continue;
                }

                bool isSelected = i < selectedCount;
                controller.TickLoweredSettlement(isSelected);
                if (!controller.HasLoweredSettlementWork)
                {
                    wakeByController.Remove(controller);
                }
                else if (!isSelected)
                {
                    Reschedule(controller, now);
                }
            }
        }
        finally
        {
            batch.Clear();
            selected.Clear();
        }
    }
}
