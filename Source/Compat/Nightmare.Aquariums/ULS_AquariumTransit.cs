using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Aquariums;
using HarmonyLib;
using NightmareCore;
using NightmareCore.StitchedAtlasGraphics;
using RimWorld;
using Verse;

namespace Universal_Lift_Structure.Compat.WithAquariums;

[StaticConstructorOnStartup]
internal static class ULS_AquariumStartup
{
    static ULS_AquariumStartup()
    {
        ULS_AquariumTransit.Bind();
        new Harmony("shiomi.UniversalLiftStructure.Aquariums").PatchAll(typeof(ULS_AquariumStartup).Assembly);
    }
}

internal static class ULS_AquariumTransit
{
    private sealed record Detached(TankNet Net, int Tick);

    private static readonly ConditionalWeakTable<ThingComp_TankNetUnit, Detached> detached = new();
    private static readonly AccessTools.FieldRef<AquariumFish, ThingWithComps> Owner =
        AccessTools.FieldRefAccess<AquariumFish, ThingWithComps>("assignedOwningTank");
    private static readonly AccessTools.FieldRef<AquariumFish, int> Deadline =
        AccessTools.FieldRefAccess<AquariumFish, int>("deathTickDueToTemperature");
    private static readonly AccessTools.FieldRef<TankNetFishManager, List<AquariumFish>> Fish =
        AccessTools.FieldRefAccess<TankNetFishManager, List<AquariumFish>>("containedFish");

    [ULS_ScratchBuffer]
    internal static Thing Transferring;

    static ULS_AquariumTransit() { }

    internal static void Bind()
    {
        ULS_LiftCompatHooks.AttachedToEdifice = (building, host) => InsideTank(building) &&
            (host == null || host.HasComp<ThingComp_FishTank>());
        ULS_DrawCompatHooks.LinkedPrintsItself = graphic => graphic is Graphic_LinkedStitched;
        ULS_DrawCompatHooks.HeldHostedDraws = structure => HeldFish(structure) is { Count: > 0 };
        ULS_DrawCompatHooks.DrawHeldHosted = DrawHeldFish;
    }

    private static List<AquariumFish> HeldFish(Building structure) =>
        structure.TryGetComp<ThingComp_FishTank>() is { } tank && detached.TryGetValue(tank, out Detached held)
            ? Fish(held.Net.FishManager)
            : null;

    private static void DrawHeldFish(Building structure)
    {
        List<AquariumFish> fish = HeldFish(structure);
        for (int i = 0; i < fish.Count; i++)
        {
            fish[i].Draw();
        }
    }

    internal static bool InsideTank(ThingWithComps thing) => !thing.def.IsEdifice() &&
        thing.HasComp<ThingComp_TankNetUnit>() && thing.def.PlaceWorkers?.Exists(worker => worker is PlaceWorker_InsideTank) == true;

    private static ThingOwner Container(ThingWithComps tank) =>
        tank.GetComp<ThingComp_MultiThingContainer>().GetDirectlyHeldThings();

    private static void Transfer(AquariumFish fish)
    {
        Thing previous = Transferring;
        Transferring = fish.FishThing;
        try
        {
            if (Container(fish.AssignedOwningTank).TryTransferToContainer(fish.FishThing,
                Container(fish.CurrentTank), canMergeWithExistingStacks: false))
            {
                Owner(fish) = fish.CurrentTank;
            }
            else
            {
                ULS_LogText.Report("ULS_Log_Error_Gameplay_Aquariums_TransferFailed", fish.FishThing, fish.CurrentTank);
            }
        }
        finally
        {
            Transferring = previous;
        }
    }

    private static void Extract(TankNet net, AquariumFish fish)
    {
        Fish(net.FishManager).Remove(fish);
        net.TemperatureManager.Notify_FishRemoved(fish, false);
        net.NutritionManager.Notify_FishRemoved(fish, false);
        net.HygieneManager.Notify_FishRemoved(fish, false);
    }

    internal static Adjacent Neighbors(Map map, IntVec3 position)
    {
        Adjacent adjacent = default;
        for (int i = 0; i < 4; i++)
        {
            IntVec3 cell = position + GenAdj.CardinalDirections[i];
            if (cell.InBounds(map))
            {
                adjacent[i] = cell.GetEdifice(map)?.GetComp<ThingComp_TankNetUnit>()?.ConnectedNet;
            }
        }

        return adjacent;
    }

    internal static void RemoveDuplicates(TankNet original, Adjacent adjacent)
    {
        RemoveDuplicates(original);
        foreach (TankNet net in adjacent)
        {
            if (net != null && net != original)
            {
                RemoveDuplicates(net);
            }
        }
    }

    private static void RemoveDuplicates(TankNet net)
    {
        for (int i = net.ContainedFish.Count - 1; i >= 0; i--)
        {
            AquariumFish fish = net.ContainedFish[i];
            TankNet current = fish.CurrentTank?.GetComp<ThingComp_FishTank>()?.ConnectedNet;
            if (current != null && current != net && Fish(current.FishManager).Contains(fish))
            {
                Extract(net, fish);
            }
        }
    }

    private static TankNet Detach(ThingComp_TankNetUnit unit, Map map)
    {
        var net = new TankNet(map);
        detached.Add(unit, new Detached(net, GenTicks.TicksGame));
        return net;
    }

    internal static void Lower(ThingComp_FishTank tank, Map map)
    {
        TankNet net = tank.ConnectedNet;
        using var _ = new PooledList<AquariumFish>(out var snapshot);
        snapshot.AddRange(net.ContainedFish);
        foreach (AquariumFish fish in snapshot)
        {
            if ((fish.CurrentTank == tank.parent) != (fish.AssignedOwningTank == tank.parent))
            {
                Transfer(fish);
            }
        }

        foreach (Thing thing in map.thingGrid.ThingsListAtFast(tank.parent.Position))
        {
            if (thing is ThingWithComps device && InsideTank(device) &&
                device.GetComp<ThingComp_TankNetUnit>() is { } unit && unit.ConnectedNet == net)
            {
                net.RemoveUnit(unit, recalculateNets: false, ejectContents: false);
                Detach(unit, map).AddUnit(unit);
            }
        }

        TankNet held = Detach(tank, map);
        held.HygieneManager.HygieneScore = net.HygieneManager.HygieneScore;
        foreach (AquariumFish fish in snapshot)
        {
            if (fish.CurrentTank == tank.parent && fish.AssignedOwningTank == tank.parent)
            {
                Extract(net, fish);
                Fish(held.FishManager).Add(fish);
            }
        }
    }

    internal static void AfterExit(ThingComp_TankNetUnit unit, Map map)
    {
        unit.ConnectedNet = detached.TryGetValue(unit, out Detached held) ? held.Net : Detach(unit, map);
    }

    internal static bool IsDetached(ThingComp_TankNetUnit unit) => detached.TryGetValue(unit, out _);

    internal static void Expose(ThingComp_TankNetUnit unit)
    {
        if (Scribe.mode == LoadSaveMode.Saving && !IsDetached(unit))
        {
            return;
        }

        detached.TryGetValue(unit, out Detached held);
        TankNet net = held?.Net;
        Scribe_Deep.Look(ref net, "ULS_detachedNet");
        if (net == null)
        {
            return;
        }

        int tick = held?.Tick ?? 0;
        if (unit is ThingComp_FishTank)
        {
            Scribe_Values.Look(ref tick, "ULS_loweredTick", 0, forceSave: true);
        }

        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            detached.Add(unit, new Detached(net, tick));
        }
    }

    [InlineArray(4)]
    internal struct Adjacent
    {
        private TankNet first;
    }

    internal static void Raise(ThingComp_TankNetUnit unit, Adjacent adjacent)
    {
        if (!detached.TryGetValue(unit, out Detached held))
        {
            return;
        }

        if (unit is ThingComp_FishTank)
        {
            ThingOwner container = Container(unit.parent);
            foreach (AquariumFish fish in held.Net.ContainedFish)
            {
                if (!container.Contains(fish.FishThing))
                {
                    ULS_LogText.Report("ULS_Log_Error_Save_Aquariums_MissingFish", unit.parent, fish.FishThing);
                    continue;
                }

                unit.ConnectedNet.AddFish(fish, unit.parent);
                ref int deadline = ref Deadline(fish);
                if (deadline != -1)
                {
                    deadline += GenTicks.TicksGame - held.Tick;
                }
            }
        }

        detached.Remove(unit);
        if (unit is ThingComp_FishTank)
        {
            RemoveDuplicates(unit.ConnectedNet, adjacent);
        }
    }
}
