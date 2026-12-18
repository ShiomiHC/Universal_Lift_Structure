namespace Universal_Lift_Structure;

internal enum ULS_CompatSettingsSlot
{
    OverhangSupport,

    WellBlocksShots
}

internal abstract class ULS_CompatSettingsSection
{
    internal abstract string Title { get; }

    internal abstract void DrawCompatGroup(Listing_Standard listing);

    internal abstract void DrawSlot(ULS_CompatSettingsSlot slot, Listing_Standard listing);

    internal abstract void ResetToDefault();

    internal abstract void Write();
}

internal static class ULS_CompatSettings
{
    private static readonly List<ULS_CompatSettingsSection> sections = new();

    internal static bool Any => sections.Count > 0;

    internal static void Register(ULS_CompatSettingsSection section)
    {
        sections.Add(section);
    }

    internal static void DrawCompatGroup(Listing_Standard listing)
    {
        foreach (ULS_CompatSettingsSection section in sections)
        {
            UniversalLiftStructureMod.DrawSectionTitle(listing, section.Title);
            section.DrawCompatGroup(listing);
        }
    }

    internal static void DrawSlot(ULS_CompatSettingsSlot slot, Listing_Standard listing)
    {
        foreach (ULS_CompatSettingsSection section in sections)
        {
            section.DrawSlot(slot, listing);
        }
    }

    internal static void ResetToDefault()
    {
        foreach (ULS_CompatSettingsSection section in sections)
        {
            section.ResetToDefault();
        }
    }

    internal static void Write()
    {
        foreach (ULS_CompatSettingsSection section in sections)
        {
            section.Write();
        }
    }
}
