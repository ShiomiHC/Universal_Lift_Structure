namespace Universal_Lift_Structure;

internal enum ULS_LiftDustKind
{
    Start,

    Process,

    End
}

internal static class ULS_LiftDust
{
    internal const int ProcessIntervalTicks = 30;

    private const float SpreadDegrees = 30f;

    private const float CoverOutset = 0.15f;

    private const float BaseScale = 1.9f;

    private static readonly Color Tint = new(0.8f, 0.8f, 0.8f);

    private readonly record struct PuffParams(float Scale, float SpeedMin, float SpeedMax, float SolidTime);

    private static readonly PuffParams StartParams = new(1.1f, 0.3f, 0.45f, 0f);
    private static readonly PuffParams ProcessParams = new(0.4f, 0.05f, 0.15f, 1.5f);
    private static readonly PuffParams EndParams = new(0.6f, 0.2f, 0.3f, 0f);

    internal static bool Suppressed;

    internal static Action<ULS_LiftDustKind, Vector3> EmitProbe;

    internal static bool BudgetBypassed;

    private const int SaturatedCount = 250;
    private const int LowPriorityCount = 200;

    private const int LifeRing = 256;
    private static readonly int[] expireTick = new int[LifeRing];
    private static readonly int[] expireCount = new int[LifeRing];
    private static Map ledgerMap;
    private static int ledgerTick = int.MinValue;
    private static int alive;

    private static int waveTick = int.MinValue;
    private static int waveCandidates;
    private static float processKeepChance = 1f;

    internal static int AliveCountForGuard(Map map)
    {
        SyncLedger(map, Find.TickManager.TicksGame);
        return alive;
    }

    private static void SyncLedger(Map map, int now)
    {
        if (map != ledgerMap || now < ledgerTick || (long)now - ledgerTick >= LifeRing)
        {
            Array.Clear(expireTick);
            Array.Clear(expireCount);
            ledgerMap = map;
            ledgerTick = now;
            alive = 0;
            waveTick = int.MinValue;
            waveCandidates = 0;
            processKeepChance = 1f;
            return;
        }

        for (int t = ledgerTick + 1; t <= now; t++)
        {
            int slot = t & (LifeRing - 1);
            if (expireTick[slot] == t)
            {
                alive -= expireCount[slot];
                expireCount[slot] = 0;
            }
        }

        ledgerTick = now;
    }

    private static bool AdmitPuff(Map map, ULS_LiftDustKind kind, float lifeSecs)
    {
        if (BudgetBypassed)
        {
            return true;
        }

        int now = Find.TickManager.TicksGame;
        SyncLedger(map, now);
        if (kind == ULS_LiftDustKind.Process)
        {
            if (now != waveTick)
            {
                int lastWave = waveTick == now - ProcessIntervalTicks ? waveCandidates : 0;
                float estimate = lastWave * ProcessWavesAlive();
                processKeepChance = estimate > LowPriorityCount ? LowPriorityCount / estimate : 1f;
                waveTick = now;
                waveCandidates = 0;
            }

            waveCandidates++;
            if (alive >= LowPriorityCount || !Rand.Chance(processKeepChance))
            {
                return false;
            }
        }
        else if (alive >= SaturatedCount)
        {
            return false;
        }

        int life = Math.Clamp((int)MathF.Ceiling(lifeSecs * 60f), 1, LifeRing - 1);
        int expire = now + life;
        int expireSlot = expire & (LifeRing - 1);
        if (expireTick[expireSlot] != expire)
        {
            expireTick[expireSlot] = expire;
            expireCount[expireSlot] = 0;
        }

        expireCount[expireSlot]++;
        alive++;
        return true;
    }

    private static float ProcessWavesAlive()
    {
        return LifeSecs(ProcessParams) * 60f / ProcessIntervalTicks;
    }

    private static float LifeSecs(PuffParams puff)
    {
        FleckDef def = ULS_FleckDefOf.ULS_LiftDustPuff;
        return def.fadeInTime + (puff.SolidTime > 0f ? puff.SolidTime : def.solidTime) + def.fadeOutTime;
    }

    internal static void Emit(Map map, ULS_GroupLiftRun run,
        List<CellRect> units, ULS_LiftDustKind kind, float? sinkFraction)
    {
        if (map == null || run == null || Suppressed || !ULS_LiftPresentation.DustActive)
        {
            return;
        }

        ULS_LiftPresenter.For(run).EmitDust(map, run, units, kind, sinkFraction);
    }

    private static PuffParams ParamsOf(ULS_LiftDustKind kind)
    {
        return kind switch
        {
            ULS_LiftDustKind.Start => StartParams,
            ULS_LiftDustKind.Process => ProcessParams,
            _ => EndParams
        };
    }

    internal static void EmitFlat(Map map, ULS_GroupLiftRun run,
        List<CellRect> units, ULS_LiftDustKind kind, float? sinkFraction)
    {
        PuffParams puff = ParamsOf(kind);

        ULS_GroupSinkCurve curve = ULS_LiftClipRenderer.GroupSinkCurve(run);
        float sinkTotal = curve.S * (1f - ULS_LiftClipRenderer.LoweredLevel);

        float visible01 = 0f;
        if (sinkFraction == null && !run.TryGetStructureVisible01(out visible01))
        {
            return;
        }

        bool atCover = sinkFraction >= 1f;
        foreach (CellRect rect in units)
        {
            float sink;
            if (atCover)
            {
                sink = 0f;
            }
            else if (sinkFraction is float fraction)
            {
                sink = fraction * sinkTotal;
            }
            else
            {
                sink = curve.Drop(visible01);
            }

            EmitUnit(map, run.groupId, rect, sink, atCover ? CoverOutset : 0f, kind, puff);
        }
    }

    private static void EmitUnit(Map map, int groupId, CellRect rect, float sink, float outset, ULS_LiftDustKind kind,
        PuffParams puff)
    {
        float x0 = rect.minX;
        float x1 = rect.maxX + 1f;
        float z0 = rect.minZ;
        float depth = rect.Height;
        float half = depth * 0.5f;

        float converge = Math.Clamp((sink - half) / half, 0f, 1f);
        if (converge >= 1f)
        {
            return;
        }

        float top = Math.Max(z0, z0 + depth - sink);
        var shape = new UnitShape(x0, x1, z0, top, (x0 + x1) * 0.5f, (z0 + top) * 0.5f, converge, outset);

        for (int x = rect.minX; x <= rect.maxX; x++)
        {
            TryEmitEdge(map, groupId, new IntVec3(x, 0, rect.maxZ), 0, shape, kind, puff);
            TryEmitEdge(map, groupId, new IntVec3(x, 0, rect.minZ), 2, shape, kind, puff);
        }

        for (int z = rect.minZ; z <= rect.maxZ; z++)
        {
            TryEmitEdge(map, groupId, new IntVec3(rect.maxX, 0, z), 1, shape, kind, puff);
            TryEmitEdge(map, groupId, new IntVec3(rect.minX, 0, z), 3, shape, kind, puff);
        }
    }

    private readonly record struct UnitShape(float X0, float X1, float Z0, float Top, float CenterX, float CenterZ,
        float Converge, float Outset);

    private static void TryEmitEdge(Map map, int groupId, IntVec3 cell, int edge, UnitShape shape,
        ULS_LiftDustKind kind, PuffParams puff)
    {
        if (!ULS_ControllerFrame.HasFrameAt(map, cell, cell + GenAdj.CardinalDirections[edge], groupId))
        {
            return;
        }

        float x;
        float z;
        switch (edge)
        {
            case 0:
                x = cell.x + Rand.Value;
                z = shape.Top;
                break;
            case 2:
                x = cell.x + Rand.Value;
                z = shape.Z0;
                break;
            default:
            {
                float lo = Math.Max(cell.z, shape.Z0);
                float hi = Math.Min(cell.z + 1f, shape.Top);
                if (hi <= lo)
                {
                    return;
                }

                x = edge == 1 ? shape.X1 : shape.X0;
                z = Rand.Range(lo, hi);
                break;
            }
        }

        float keep = 1f - shape.Converge;
        if (shape.Converge > 0f)
        {
            if (!Rand.Chance(keep))
            {
                return;
            }

            x = shape.CenterX + (x - shape.CenterX) * keep;
            z = shape.CenterZ + (z - shape.CenterZ) * keep;
        }

        IntVec3 normal = GenAdj.CardinalDirections[edge];
        x += normal.x * shape.Outset;
        z += normal.z * shape.Outset;

        Vector3 position = new(x, AltitudeLayer.MoteLow.AltitudeFor(), z);
        EmitProbe?.Invoke(kind, position);
        if (!position.ShouldSpawnMotesAt(map) || !AdmitPuff(map, kind, LifeSecs(puff)))
        {
            return;
        }

        FleckCreationData data = FleckMaker.GetDataStatic(position, map, ULS_FleckDefOf.ULS_LiftDustPuff,
            BaseScale * puff.Scale);
        data.rotationRate = Rand.Range(-60, 60);
        data.velocityAngle = edge * 90f + Rand.Range(-SpreadDegrees, SpreadDegrees);
        data.velocitySpeed = Rand.Range(puff.SpeedMin, puff.SpeedMax) * keep;
        if (puff.SolidTime > 0f)
        {
            data.solidTimeOverride = puff.SolidTime;
        }

        data.instanceColor = Tint;
        map.flecks.CreateFleck(data);
    }

    internal static void EmitInShaft(Map map, int groupId, List<CellRect> units, ULS_LiftDustKind kind, float inset,
        float riseScale, float maxLifeSecs, Action<Vector3, float, float> raise)
    {
        PuffParams puff = ParamsOf(kind);
        foreach (CellRect rect in units)
        {
            for (int x = rect.minX; x <= rect.maxX; x++)
            {
                TryEmitInShaft(map, groupId, new IntVec3(x, 0, rect.maxZ), 0,
                    new Vector2(x + Rand.Value, rect.maxZ + 1f - inset), kind, puff, riseScale, maxLifeSecs, raise);
                TryEmitInShaft(map, groupId, new IntVec3(x, 0, rect.minZ), 2,
                    new Vector2(x + Rand.Value, rect.minZ + inset), kind, puff, riseScale, maxLifeSecs, raise);
            }

            for (int z = rect.minZ; z <= rect.maxZ; z++)
            {
                TryEmitInShaft(map, groupId, new IntVec3(rect.maxX, 0, z), 1,
                    new Vector2(rect.maxX + 1f - inset, z + Rand.Value), kind, puff, riseScale, maxLifeSecs, raise);
                TryEmitInShaft(map, groupId, new IntVec3(rect.minX, 0, z), 3,
                    new Vector2(rect.minX + inset, z + Rand.Value), kind, puff, riseScale, maxLifeSecs, raise);
            }
        }
    }

    private static void TryEmitInShaft(Map map, int groupId, IntVec3 cell, int edge, Vector2 at, ULS_LiftDustKind kind,
        PuffParams puff, float riseScale, float maxLifeSecs, Action<Vector3, float, float> raise)
    {
        FleckDef def = ULS_FleckDefOf.ULS_LiftDustPuff;
        float solid = puff.SolidTime > 0f ? puff.SolidTime : def.solidTime;
        solid = MathF.Min(solid, maxLifeSecs - def.fadeInTime - def.fadeOutTime);
        if (solid < 0f)
        {
            return;
        }

        if (!ULS_ControllerFrame.HasFrameAt(map, cell, cell + GenAdj.CardinalDirections[edge], groupId))
        {
            return;
        }

        Vector3 position = new(at.x, AltitudeLayer.MoteLow.AltitudeFor(), at.y);
        EmitProbe?.Invoke(kind, position);
        if (!position.ShouldSpawnMotesAt(map) ||
            !AdmitPuff(map, kind, def.fadeInTime + solid + def.fadeOutTime))
        {
            return;
        }

        FleckCreationData data = FleckMaker.GetDataStatic(position, map, def, BaseScale * puff.Scale);
        data.rotationRate = Rand.Range(-60, 60);
        data.velocitySpeed = 0f;
        data.solidTimeOverride = solid;
        data.instanceColor = Tint;
        raise(data.spawnPosition, Rand.Range(puff.SpeedMin, puff.SpeedMax) * riseScale, data.scale);
        map.flecks.CreateFleck(data);
    }
}
