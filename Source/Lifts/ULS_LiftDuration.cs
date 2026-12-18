namespace Universal_Lift_Structure;

internal static class ULS_LiftDuration
{
    private const float AnchorMass = 2.5f;
    private const float AnchorTicks = 120f;

    private const float MassExponent = 0.378f;

    private const float HitPointFallbackFactor = 0.2f;
    private const float HitPointFallbackExponent = 1.02f;
    private const float NoHitPointFallbackMass = AnchorMass;

    internal const int MaxTicks = 2000;

    private const float FloorTicksPerHeight = 30f;

    internal const int DefaultFloorTicks = (int)FloorTicksPerHeight;

    private const float MinHeightFactor = 0.3f;
    private const float MaxHeightFactor = 4f;

    private const float HeightExponent = 0.5f;

    internal const float PlatformTicksPerHeight = 60f;

    internal const float DefaultPlatformHeight = 1f;

    private static readonly Dictionary<(ThingDef def, ThingDef stuff), (float baseTicks, int floorTicks,
        float platformHeight)> cache = new();

    private static readonly HashSet<string> unmeasurableWarnedDefs = new();

    internal static int ApplyTrayFactor(int ticks, int trayCount)
    {
        if (trayCount <= 1)
        {
            return ticks;
        }

        float factor = 1f + UniversalLiftStructureMod.Settings.trayLiftSlowdownPerTray * (trayCount - 1);
        return Math.Min(MaxTicks, (int)MathF.Round(ticks * factor));
    }

    internal static int CalculateStructureTicks(Thing thing)
    {
        (float baseTicks, int floorTicks) = Lookup(thing);
        float scale = UniversalLiftStructureMod.Settings?.liftDurationScale ?? 1f;
        return Math.Clamp((int)MathF.Round(baseTicks * scale), floorTicks, MaxTicks);
    }

    internal static int FloorTicks(Thing thing)
    {
        return Lookup(thing).floorTicks;
    }

    internal static (float baseTicks, int floorTicks) Lookup(Thing thing)
    {
        (float baseTicks, int floorTicks, _) = LookupEntry(thing);
        return (baseTicks, floorTicks);
    }

    internal static float PlatformHeight(Thing thing)
    {
        return LookupEntry(thing).platformHeight;
    }

    internal static int PlatformTicks(float height)
    {
        float scale = UniversalLiftStructureMod.Settings?.liftDurationScale ?? 1f;
        return Math.Clamp((int)MathF.Round(PlatformTicksPerHeight * height * scale), 1, MaxTicks);
    }

    private static (float baseTicks, int floorTicks, float platformHeight) LookupEntry(Thing thing)
    {
        (ThingDef def, ThingDef stuff) key = (thing.def, thing.Stuff);
        if (!cache.TryGetValue(key, out (float baseTicks, int floorTicks, float platformHeight) entry))
        {
            float height = HeightFactor(thing);
            entry = (AnchorTicks * MathF.Pow(EquivalentMass(thing) / AnchorMass, MassExponent)
                    * MathF.Pow(height, HeightExponent),
                Math.Clamp((int)MathF.Round(FloorTicksPerHeight * height), 1, MaxTicks),
                Math.Clamp(MathF.Max(TextureHeightRatio(thing), thing.def.fillPercent), MinHeightFactor,
                    MaxHeightFactor));
            cache.Add(key, entry);
        }

        return entry;
    }

    internal static int TicksAtSpeed(int baseTicks, int floorTicks, float speedFactor)
    {
        return speedFactor <= 1f
            ? baseTicks
            : Math.Clamp((int)MathF.Round(baseTicks / speedFactor), floorTicks, MaxTicks);
    }

    internal static void ClearCache()
    {
        cache.Clear();
    }

    internal static bool IsEmpty => cache.Count == 0;

    internal static float EquivalentMass(Thing thing)
    {
        List<ThingDefCountClass> costs = thing.def.CostListAdjusted(thing.Stuff, errorOnNullStuff: false);
        float mass = 0f;
        if (costs != null)
        {
            foreach (ThingDefCountClass cost in costs)
            {
                mass += cost.count * cost.thingDef.GetStatValueAbstract(StatDefOf.Mass);
            }
        }

        if (mass > 0f)
        {
            return mass;
        }

        return thing.def.StatBaseDefined(StatDefOf.MaxHitPoints)
            ? HitPointFallbackFactor * MathF.Pow(thing.MaxHitPoints, HitPointFallbackExponent)
            : NoHitPointFallbackMass;
    }

    internal static float HeightFactor(Thing thing)
    {
        float textureRatio = TextureHeightRatio(thing);
        float fillPercent = thing.def.fillPercent;
        float height = fillPercent > 0f
            ? fillPercent + MathF.Max(0f, textureRatio - 1f)
            : textureRatio;
        return Math.Clamp(height, MinHeightFactor, MaxHeightFactor);
    }

    internal static float TextureHeightRatio(Thing thing)
    {
        ThingDef def = thing.def;
        float footprintDepth = def.size.z;
        if (def.graphicData == null || footprintDepth <= 0f)
        {
            return 1f;
        }

        if (def.graphicData.linkFlags != LinkFlags.None || def.graphic is Graphic_Linked)
        {
            return 1f;
        }

        float ratio = OpaqueHeightRatio(def.graphic, thing.Stuff, footprintDepth, out bool unmeasurable);
        if (unmeasurable)
        {
            WarnUnmeasurableOnce(thing.def);
        }

        return ratio;
    }

    private static float OpaqueHeightRatio(Graphic graphic, ThingDef stuff, float footprintDepth,
        out bool unmeasurable)
    {
        unmeasurable = false;

        if (graphic is Graphic_Random random)
        {
            return MaxSubGraphicRatio(random.SubGraphicsCount, random.SubGraphicAtIndex, stuff, footprintDepth,
                ref unmeasurable);
        }

        if (graphic is Graphic_Indexed indexed)
        {
            return MaxSubGraphicRatio(indexed.SubGraphicsCount, indexed.SubGraphicAtIndex, stuff, footprintDepth,
                ref unmeasurable);
        }

        if (graphic is Graphic_Appearances appearances)
        {
            return OpaqueHeightRatio(appearances.SubGraphicFor(stuff), stuff, footprintDepth, out unmeasurable);
        }

        Texture2D texture = graphic.MatAt(Rot4.South)?.mainTexture as Texture2D;
        if (texture == null)
        {
            unmeasurable = true;
            return 1f;
        }

        if (!ULS_TextureOpaqueBounds.TryGetVerticalBounds(texture, out float minV, out float maxV))
        {
            unmeasurable = texture.CoreTexture == null || !texture.CoreTexture.CanRehydrate;
            return 1f;
        }

        return (maxV - minV) * graphic.drawSize.y / footprintDepth;
    }

    private static float MaxSubGraphicRatio(int count, Func<int, Graphic> at, ThingDef stuff, float footprintDepth,
        ref bool unmeasurable)
    {
        float best = float.MinValue;
        for (int i = 0; i < count; i++)
        {
            bool childUnmeasurable;
            float ratio = OpaqueHeightRatio(at(i), stuff, footprintDepth, out childUnmeasurable);
            unmeasurable |= childUnmeasurable;
            best = MathF.Max(best, ratio);
        }

        return best == float.MinValue ? 1f : best;
    }

    private static void WarnUnmeasurableOnce(ThingDef def)
    {
        if (!unmeasurableWarnedDefs.Add(def.defName))
        {
            return;
        }

        ULS_LogText.Report("ULS_Log_Warning_Gameplay_LiftDuration_TextureUnreadable", def.defName);
    }
}
