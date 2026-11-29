namespace Universal_Lift_Structure;

public class ULS_LoweredTickMapComponent : MapComponent
{
    private readonly HashSet<Thing> scheduled = new();

    private readonly HashSet<Thing> everyTick = new();
    private readonly Dictionary<Thing, int> wakeTick = new();
    private readonly PriorityQueue<Thing, int> dueQueue = new();

    private readonly List<Thing> tickBuffer = new();

    private int lastTick = int.MinValue;

    internal IReadOnlyCollection<Thing> RosterForGuard
    {
        get
        {
            var hosts = new HashSet<Thing>();
            foreach (Thing thing in scheduled)
            {
                if (HostOf(thing) is { } host)
                {
                    hosts.Add(host);
                }
            }

            return hosts;
        }
    }

    internal int WakeTickForGuard(Thing host)
    {
        int wake = int.MinValue;
        foreach (Thing thing in scheduled)
        {
            if (HostOf(thing) != host)
            {
                continue;
            }

            if (everyTick.Contains(thing))
            {
                return -1;
            }

            if (wakeTick.TryGetValue(thing, out int due) && (wake == int.MinValue || due < wake))
            {
                wake = due;
            }
        }

        return wake;
    }

    public ULS_LoweredTickMapComponent(Map map) : base(map)
    {
    }

    internal void Register(Thing host)
    {
        if (host is not IThingHolder holder || host.Destroyed || holder.GetDirectlyHeldThings() is not { } contents)
        {
            return;
        }

        for (int i = 0; i < contents.Count; i++)
        {
            RegisterThing(contents[i]);
        }
    }

    internal void RegisterThing(Thing thing)
    {
        if (thing == null || thing.Destroyed)
        {
            return;
        }

        int now = Find.TickManager.TicksGame;
        Schedule(thing, lastTick == now ? now + 1 : now);
    }

    private void Schedule(Thing thing, int from)
    {
        int due = ULS_LoweredTick.NextDueTick(thing, from);
        if (due == int.MaxValue)
        {
            Remove(thing);
            return;
        }

        scheduled.Add(thing);
        if (due == from && ULS_LoweredTick.NextDueTick(thing, from + 1) == from + 1)
        {
            wakeTick.Remove(thing);
            everyTick.Add(thing);
            return;
        }

        Enqueue(thing, due);
    }

    private void Enqueue(Thing thing, int due)
    {
        everyTick.Remove(thing);
        wakeTick[thing] = due;
        dueQueue.Enqueue(thing, due);
    }

    private void Remove(Thing thing)
    {
        scheduled.Remove(thing);
        everyTick.Remove(thing);
        wakeTick.Remove(thing);
    }

    private Thing HostOf(Thing thing)
    {
        if (thing == null || thing.Destroyed ||
            thing.holdingOwner?.Owner is not Thing_ULS_ControllerContainer container ||
            container.Destroyed || container.Component is not { } component || component.map != map)
        {
            return null;
        }

        return container;
    }

    internal void RebuildAll()
    {
        scheduled.Clear();
        everyTick.Clear();
        wakeTick.Clear();
        dueQueue.Clear();

        if (ULS_ControllerContainerMapComponent.For(map) is { } containerComp)
        {
            IReadOnlyList<Thing_ULS_ControllerContainer> containers = containerComp.AllContainers;
            for (int i = 0; i < containers.Count; i++)
            {
                Register(containers[i]);
            }
        }
    }

    public override void FinalizeInit()
    {
        base.FinalizeInit();
        RebuildAll();
    }

    public override void MapComponentTick()
    {
        int now = Find.TickManager.TicksGame;
        if (now < lastTick)
        {
            tickBuffer.Clear();
            tickBuffer.AddRange(scheduled);
            everyTick.Clear();
            wakeTick.Clear();
            dueQueue.Clear();
            foreach (Thing thing in tickBuffer)
            {
                Schedule(thing, now);
            }
        }

        lastTick = now;
        if (scheduled.Count == 0)
        {
            return;
        }

        tickBuffer.Clear();
        tickBuffer.AddRange(everyTick);
        while (dueQueue.TryPeek(out Thing queued, out int due) && due <= now)
        {
            dueQueue.Dequeue();
            if (wakeTick.TryGetValue(queued, out int wake) && wake == due)
            {
                wakeTick.Remove(queued);
                tickBuffer.Add(queued);
            }
        }

        for (int i = 0; i < tickBuffer.Count; i++)
        {
            Thing thing = tickBuffer[i];
            if (HostOf(thing) == null)
            {
                Remove(thing);
                continue;
            }

            ULS_LoweredTick.TickThing(thing);
            if (HostOf(thing) == null)
            {
                Remove(thing);
                continue;
            }

            ULS_LoweredBreakout.TickThing(thing);
            if (HostOf(thing) == null)
            {
                Remove(thing);
                continue;
            }

            if (everyTick.Contains(thing))
            {
                continue;
            }

            int next = ULS_LoweredTick.NextDueTick(thing, now + 1);
            if (next == int.MaxValue)
            {
                Remove(thing);
            }
            else
            {
                Enqueue(thing, next);
            }
        }

        tickBuffer.Clear();
    }
}
