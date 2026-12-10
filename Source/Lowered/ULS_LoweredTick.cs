namespace Universal_Lift_Structure;

internal static class ULS_LoweredTick
{
    internal static bool NeedsTickThing(Thing thing)
    {
        if (thing == null || thing.Destroyed ||
            UniversalLiftStructureMod.Settings is not { tickLoweredContents: true })
        {
            return false;
        }

        ULS_LoweredKind kind = ULS_LoweredContents.KindOf(thing);
        if (kind == ULS_LoweredKind.OtherCollectible)
        {
            return false;
        }

        if (kind is not (ULS_LoweredKind.Edifice or ULS_LoweredKind.NonEdificeBuilding))
        {
            return LooseCadence(thing) != 0;
        }

        if (thing is ThingWithComps withConditions && withConditions.GetComp<CompCauseGameCondition>() != null)
        {
            return true;
        }

        if (thing is IThingHolder holder &&
            (thing is not IThingHolderTickable tickable || tickable.ShouldTickContents) &&
            !ThingOwnerUtility.ContentsSuspended(holder))
        {
            return true;
        }

        TickerType tickerType = thing.def.tickerType;
        if (tickerType == TickerType.Normal)
        {
            return thing.TryGetComp<CompTransporter>() != null || thing.TryGetComp<CompThingContainer>() != null;
        }

        return tickerType == TickerType.Rare && thing.TryGetComp<CompGenepackContainer>() != null;
    }

    private static int LooseCadence(Thing thing)
    {
        if (thing is Pawn or IThingHolder || thing.TryGetComp<CompTransporter>() != null)
        {
            return 1;
        }

        return thing.def.tickerType switch
        {
            TickerType.Normal => 1,
            TickerType.Rare => GenTicks.TickRareInterval,
            TickerType.Long => GenTicks.TickLongInterval,
            _ => 0,
        };
    }

    internal static int NextDueTick(Thing thing, int from)
    {
        if (!NeedsTickThing(thing))
        {
            return int.MaxValue;
        }

        int cadence = ULS_LoweredContents.IsStructure(thing) ? 1 : LooseCadence(thing);
        if (cadence == 1)
        {
            return from;
        }

        int phase = unchecked(from + thing.thingIDNumber.HashOffset()) % cadence;
        if (phase < 0)
        {
            phase += cadence;
        }

        return phase == 0 ? from : from + (cadence - phase);
    }

    internal static void TickThing(Thing thing)
    {
        if (ULS_LoweredContents.KindOf(thing) == ULS_LoweredKind.OtherCollectible)
        {
            return;
        }

        if (ULS_LoweredContents.IsStructure(thing))
        {
            TickStructureContents(thing);
        }
        else if (thing is Pawn pawn)
        {
            ULS_LoweredRest.Tick(pawn);
        }
        else
        {
            thing.DoTick();
        }
    }

    private static void TickStructureContents(Thing structure)
    {
        if (structure is IThingHolder holder &&
            (structure is not IThingHolderTickable tickable || tickable.ShouldTickContents) &&
            !ThingOwnerUtility.ContentsSuspended(holder))
        {
            using var _ = new PooledList<IThingHolder>(out var holders);
            holders.Add(holder);
            holder.GetChildHolders(holders);
            for (int i = 0; i < holders.Count; i++)
            {
                holders[i].GetDirectlyHeldThings()?.DoTick();
                if (structure.Destroyed)
                {
                    return;
                }
            }
        }

        if (structure.Destroyed)
        {
            return;
        }

        TickerType tickerType = structure.def.tickerType;

        if (tickerType == TickerType.Normal && structure.TryGetComp<CompTransporter>() is { } transporter)
        {
            if (transporter.Props.shouldTickContents)
            {
                transporter.innerContainer.DoTick();
            }
            else if (transporter.Props.restEffectiveness != 0f)
            {
                for (int i = 0; i < transporter.innerContainer.Count; i++)
                {
                    if (transporter.innerContainer[i] is Pawn { Dead: false } pawn && pawn.needs.rest != null)
                    {
                        pawn.needs.rest.TickResting(transporter.Props.restEffectiveness);
                    }
                }
            }
        }

        if (tickerType == TickerType.Normal)
        {
            if (structure is ThingWithComps withComps)
            {
                foreach (CompThingContainer container in withComps.GetComps<CompThingContainer>())
                {
                    container.innerContainer.DoTick();
                }
            }
        }

        if (tickerType == TickerType.Rare && structure.IsHashIntervalTick(250) &&
            structure.TryGetComp<CompGenepackContainer>() is { } genepacks)
        {
            for (int i = 0; i < genepacks.innerContainer.Count; i++)
            {
                genepacks.innerContainer[i].TickRare();
            }
        }

        if (structure is ThingWithComps conditionHost)
        {
            foreach (CompCauseGameCondition condition in conditionHost.GetComps<CompCauseGameCondition>())
            {
                condition.CompTick();
                if (structure.Destroyed)
                {
                    return;
                }
            }
        }
    }
}
