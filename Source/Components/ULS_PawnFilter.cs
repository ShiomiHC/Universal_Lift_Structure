using System.Collections.Frozen;

namespace Universal_Lift_Structure;

[Flags]
public enum ULS_FactionBucket
{
    None = 0,
    PlayerFaction = 1,
    Slave = 2,
    ColonyPrisoner = 4,
    OtherFaction = 8,
    NoFaction = 16,
    All = PlayerFaction | Slave | ColonyPrisoner | OtherFaction | NoFaction
}

[Flags]
public enum ULS_PawnTypeBucket
{
    None = 0,
    Humanlike = 1,
    Animal = 2,
    Mechanoid = 4,
    EntityOrSubhuman = 8,
    All = Humanlike | Animal | Mechanoid | EntityOrSubhuman
}

public enum ULS_ThreatCondition
{
    Any,
    Hostile,
    ActiveThreat,
    NonHostile
}

public readonly struct ULS_PawnFilterRule : IEquatable<ULS_PawnFilterRule>
{
    public readonly ULS_FactionBucket factions;
    public readonly ULS_PawnTypeBucket types;
    public readonly ULS_ThreatCondition threat;

    private readonly FrozenSet<string> excludedRaces;

    public ULS_PawnFilterRule(ULS_FactionBucket factions, ULS_PawnTypeBucket types, ULS_ThreatCondition threat,
        IEnumerable<string> excludedRaces = null)
    {
        this.factions = factions;
        this.types = types;
        this.threat = threat;
        this.excludedRaces = excludedRaces?.ToFrozenSet() ?? FrozenSet<string>.Empty;
    }

    public FrozenSet<string> ExcludedRaces => excludedRaces ?? FrozenSet<string>.Empty;

    public bool IsRaceExcluded(ThingDef race) => ExcludedRaces.Contains(race.defName);

    public ULS_PawnFilterRule WithRaceExcluded(ThingDef race, bool excluded)
    {
        HashSet<string> next = new(ExcludedRaces);
        if (excluded)
        {
            next.Add(race.defName);
        }
        else
        {
            next.Remove(race.defName);
        }

        return new ULS_PawnFilterRule(factions, types, threat, next);
    }

    public bool MatchesNothing
    {
        get
        {
            if (factions == ULS_FactionBucket.None)
            {
                return true;
            }

            if (types != ULS_PawnTypeBucket.None)
            {
                return false;
            }

            FrozenSet<string> excluded = ExcludedRaces;
            return ULS_PawnFilterRaces.Residual.All(race => excluded.Contains(race.defName));
        }
    }

    public bool Matches(Pawn pawn)
    {
        if (pawn is null or { Destroyed: true } or { Dead: true } or { Spawned: false })
        {
            return false;
        }

        if ((factions & FactionBucketOf(pawn)) == 0)
        {
            return false;
        }

        ULS_PawnTypeBucket type = TypeBucketOf(pawn);
        if (type == ULS_PawnTypeBucket.None ? ExcludedRaces.Contains(pawn.def.defName) : (types & type) == 0)
        {
            return false;
        }

        return threat switch
        {
            ULS_ThreatCondition.Any => true,
            ULS_ThreatCondition.Hostile => pawn.HostileTo(Faction.OfPlayer),
            ULS_ThreatCondition.ActiveThreat => GenHostility.IsActiveThreatTo(pawn, Faction.OfPlayer),
            ULS_ThreatCondition.NonHostile => !pawn.HostileTo(Faction.OfPlayer),
            _ => throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_PawnFilter_UnknownThreat", threat))
        };
    }

    public static ULS_FactionBucket FactionBucketOf(Pawn pawn)
    {
        if (pawn.IsPrisonerOfColony)
        {
            return ULS_FactionBucket.ColonyPrisoner;
        }

        Faction faction = pawn.Faction;
        if (faction == null)
        {
            return ULS_FactionBucket.NoFaction;
        }

        if (faction == Faction.OfPlayer)
        {
            return pawn.IsSlave ? ULS_FactionBucket.Slave : ULS_FactionBucket.PlayerFaction;
        }

        return ULS_FactionBucket.OtherFaction;
    }

    public static ULS_PawnTypeBucket TypeBucketOf(Pawn pawn)
    {
        if (pawn.IsEntity || pawn.IsSubhuman)
        {
            return ULS_PawnTypeBucket.EntityOrSubhuman;
        }

        RaceProperties race = pawn.RaceProps;
        if (race.IsMechanoid)
        {
            return ULS_PawnTypeBucket.Mechanoid;
        }

        if (race.Animal)
        {
            return ULS_PawnTypeBucket.Animal;
        }

        return race.Humanlike ? ULS_PawnTypeBucket.Humanlike : ULS_PawnTypeBucket.None;
    }

    public bool Equals(ULS_PawnFilterRule other) =>
        factions == other.factions && types == other.types && threat == other.threat &&
        ExcludedRaces.SetEquals(other.ExcludedRaces);

    public override bool Equals(object obj) => obj is ULS_PawnFilterRule other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(factions, types, threat, ExcludedRaces.Count);
}

public sealed class ULS_PawnFilter : IExposable, IRenameable
{
    public string uid;
    public string label;
    public Color color = Color.white;
    public ULS_PawnFilterRule rule;
    private readonly string presetLabelKey;

    public ULS_PawnFilter()
    {
    }

    internal ULS_PawnFilter(string uid, string presetLabelKey, Color color, ULS_PawnFilterRule rule)
    {
        this.uid = uid;
        this.presetLabelKey = presetLabelKey;
        this.color = color;
        this.rule = rule;
    }

    public bool IsPreset => presetLabelKey != null;

    public string Label => IsPreset ? presetLabelKey.Translate().ToString() : label;

    public string RenamableLabel
    {
        get => Label;
        set => label = value;
    }

    public string BaseLabel => Label;

    public string InspectLabel => Label;

    public void CopyFrom(ULS_PawnFilter other)
    {
        label = other.Label;
        color = other.color;
        rule = other.rule;
    }

    internal ULS_PawnFilter CloneWithUid()
    {
        ULS_PawnFilter clone = new() { uid = uid };
        clone.CopyFrom(this);
        return clone;
    }

    public void ExposeData()
    {
        if (IsPreset)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Save_PawnFilter_PresetNotSaved", uid));
        }

        int factions = (int)rule.factions;
        int types = (int)rule.types;
        ULS_ThreatCondition threat = rule.threat;
        List<string> excludedRaces = rule.ExcludedRaces.Order().ToList();
        Scribe_Values.Look(ref uid, "uid");
        Scribe_Values.Look(ref label, "label");
        Scribe_Values.Look(ref color, "color", Color.white);
        Scribe_Values.Look(ref factions, "factions");
        Scribe_Values.Look(ref types, "types");
        Scribe_Values.Look(ref threat, "threat");
        Scribe_Collections.Look(ref excludedRaces, "excludedRaces", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            rule = new ULS_PawnFilterRule((ULS_FactionBucket)factions & ULS_FactionBucket.All,
                (ULS_PawnTypeBucket)types & ULS_PawnTypeBucket.All, threat, excludedRaces);
        }
    }
}

internal static class ULS_PawnFilterRaces
{
    private static List<ThingDef> residual;

    internal static List<ThingDef> Residual => residual ??= DefDatabase<ThingDef>.AllDefsListForReading
        .Where(d => d.category == ThingCategory.Pawn && d.race != null && !d.race.Humanlike && !d.race.Animal &&
                    !d.race.IsMechanoid && !d.race.IsAnomalyEntity)
        .OrderBy(d => d.label)
        .ToList();
}
