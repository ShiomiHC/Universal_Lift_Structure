namespace Universal_Lift_Structure;

internal static class ULS_LogLocate
{
    internal static ULS_LogText.Part Vanilla => ULS_LogText.Fragment("ULS_Log_Frag_Locate_Vanilla");

    internal static ULS_LogText.Part Member(ULS_LogText.Part source, string target) =>
        ULS_LogText.Fragment("ULS_Log_Frag_Locate_Member", source, target);

    internal static ULS_LogText.Part Site(ULS_LogText.Part source, string method, ULS_LogText.Part site) =>
        ULS_LogText.Fragment("ULS_Log_Frag_Locate_Site", source, method, site);

    internal static ULS_LogText.Part Mod(string packageId) =>
        ULS_LogText.Fragment("ULS_Log_Frag_Locate_Mod",
            ModLister.GetActiveModWithIdentifier(packageId, ignorePostfix: true)?.Name ?? packageId);

    internal static ULS_LogText.Part VanillaMember(string target) => Member(Vanilla, target);

    internal static ULS_LogText.Part VanillaSite(string method, ULS_LogText.Part site) => Site(Vanilla, method, site);
}
