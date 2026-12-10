namespace Universal_Lift_Structure;

internal static class ULS_LoweredBreakout
{
    private static readonly Func<Verb, bool> TryCastShotCall =
        AccessTools.MethodDelegate<Func<Verb, bool>>(AccessTools.Method(typeof(Verb_MeleeAttack), "TryCastShot"));

    private static readonly AccessTools.FieldRef<Verb, LocalTargetInfo> CurrentTargetField =
        AccessTools.FieldRefAccess<Verb, LocalTargetInfo>("currentTarget");

    [ULS_ScratchBuffer]
    private static Pawn striking;

    internal static bool SpawnedOrStriking(Thing thing)
    {
        return thing.Spawned || striking != null && thing == striking;
    }

    internal static bool CanHitTargetOrStriking(Verb verb, LocalTargetInfo target)
    {
        return striking != null && verb.CasterPawn == striking || verb.CanHitTarget(target);
    }

    internal static void FaceIfPresent(Pawn_RotationTracker tracker, Vector3 facing)
    {
        if (tracker != null)
        {
            tracker.Face(facing);
        }
    }

    internal static void TickThing(Thing thing)
    {
        Building_LiftController target = ULS_LoweredSubtree.ControllerFor(thing);
        if (target == null || target.Destroyed)
        {
            return;
        }

        if (thing is Pawn pawn)
        {
            if (PlatformPawnBreakingOut(pawn, target))
            {
                TryStrike(pawn, target);
            }
        }
        else if (thing is Building_HoldingPlatform platform)
        {
            if (PlatformEntityBreakingOut(platform, platform.ParentHolder as Thing, target))
            {
                ULS_LoweredThreats.TransferFromPlatform(platform);
            }
        }
        else if (thing.TryGetComp<CompTransporter>() is { } transporter)
        {
            StrikeTransporterCrew(transporter, target);
        }
    }

    private static bool PlatformPawnBreakingOut(Pawn pawn, Building_LiftController controller)
    {
        if (pawn.Dead || pawn.Downed)
        {
            return false;
        }

        if (pawn.stances.stunner.Stunned)
        {
            ULS_LoweredElapsed.ExpireStun(pawn, controller.RecordFor(pawn), Find.TickManager.TicksGame);
            if (pawn.stances.stunner.Stunned)
            {
                return false;
            }
        }

        return (pawn.ParentHolder as Thing_ULS_ControllerContainer)?.RecordOf(pawn) is { entityBreakout: true } ||
               pawn.HostileTo(Faction.OfPlayer) || pawn.MentalStateDef?.IsAggro == true;
    }

    private static bool PlatformEntityBreakingOut(Building_HoldingPlatform platform, Thing host,
        Building_LiftController target)
    {
        ULS_LoweredRecord record = host is Thing_ULS_ControllerContainer container
            ? container.RecordOf(platform)
            : target.RecordFor(platform);
        if (record is not { entityBreakout: true } || platform.HeldPawn == null)
        {
            return false;
        }

        record.entityBreakout = false;
        return true;
    }

    private static void StrikeTransporterCrew(CompTransporter transporter, Building_LiftController target)
    {
        ThingOwner cabin = transporter.innerContainer;
        using var _ = new PooledList<Thing>(out var snapshot);
        for (int i = 0; i < cabin.Count; i++)
        {
            snapshot.Add(cabin[i]);
        }

        for (int i = 0; i < snapshot.Count; i++)
        {
            if (snapshot[i] is not Pawn pawn || pawn.holdingOwner != cabin)
            {
                continue;
            }

            if (pawn.MentalStateDef?.IsAggro == true && CanStrike(pawn))
            {
                TryStrike(pawn, target);
            }

            if (target.Destroyed)
            {
                return;
            }
        }
    }

    private static bool CanStrike(Pawn pawn)
    {
        return pawn != null && !pawn.Dead && !pawn.Downed && !pawn.stances.stunner.Stunned;
    }

    private static void TryStrike(Pawn attacker, Building_LiftController target)
    {
        if (attacker.meleeVerbs.GetUpdatedAvailableVerbsList(false).Count == 0)
        {
            TryAbilityStrike(attacker, target);
            return;
        }

        Verb verb = attacker.meleeVerbs.TryGetMeleeVerb(target);
        if (verb is not Verb_MeleeAttack)
        {
            return;
        }

        int cooldown = verb.verbProps.AdjustedCooldownTicks(verb, attacker);
        if (Find.TickManager.TicksGame < attacker.mindState.lastAttackTargetTick + cooldown)
        {
            return;
        }

        if (attacker.stances.FullBodyBusy)
        {
            attacker.stances.CancelBusyStanceHard();
        }

        var targ = new LocalTargetInfo(target);
        CurrentTargetField(verb) = targ;
        striking = attacker;
        try
        {
            TryCastShotCall(verb);
        }
        finally
        {
            striking = null;
        }

        if (attacker.Dead)
        {
            return;
        }

        attacker.mindState.lastAttackTargetTick = Find.TickManager.TicksGame;
        attacker.mindState.lastAttackedTarget = targ;
        attacker.MentalState?.Notify_AttackedTarget(targ);
        attacker.health?.Notify_UsedVerb(verb, targ);
        verb.EquipmentSource?.Notify_UsedWeapon(attacker);
    }

    private static void TryAbilityStrike(Pawn attacker, Building_LiftController target)
    {
        if (attacker.abilities == null)
        {
            return;
        }

        List<Ability> abilities = attacker.abilities.AllAbilitiesForReading;
        for (int i = 0; i < abilities.Count; i++)
        {
            Ability ability = abilities[i];
            if (ability.verb is not Verb_LaunchProjectile shoot || shoot.Projectile is not { projectile: { damageDef: not null } projectile } ||
                !ability.CanCast.Accepted)
            {
                continue;
            }

            int shots = Math.Max(1, shoot.verbProps.burstShotCount);
            for (int s = 0; s < shots && !target.Destroyed; s++)
            {
                target.TakeDamage(new DamageInfo(projectile.damageDef, projectile.GetDamageAmount(null),
                    projectile.GetArmorPenetration(null), -1f, attacker, null, null,
                    DamageInfo.SourceCategory.ThingOrUnknown, target, !attacker.Drafted));
            }

            Find.BattleLog.Add(new BattleLogEntry_RangedImpact(attacker, target, target, null, shoot.Projectile, null));
            ability.StartCooldown(ability.def.cooldownTicksRange.RandomInRange);

            if (attacker.Dead)
            {
                return;
            }

            var targ = new LocalTargetInfo(target);
            attacker.mindState.lastAttackTargetTick = Find.TickManager.TicksGame;
            attacker.mindState.lastAttackedTarget = targ;
            attacker.MentalState?.Notify_AttackedTarget(targ);
            attacker.health?.Notify_UsedVerb(ability.verb, targ);
            return;
        }
    }

    private const float LungeDistance = 0.25f;
    private const float LungeDropPerTick = 0.018f;

    internal static float StrikeLungeMagnitude(Thing thing, IntVec3 cell)
    {
        if (thing is not Pawn { Dead: false, mindState: { } mind } ||
            mind.lastAttackedTarget.Thing is not Building_LiftController target || target.Position != cell)
        {
            return 0f;
        }

        return Math.Max(0f,
            LungeDistance - LungeDropPerTick * (Find.TickManager.TicksGame - mind.lastAttackTargetTick + 1));
    }
}
