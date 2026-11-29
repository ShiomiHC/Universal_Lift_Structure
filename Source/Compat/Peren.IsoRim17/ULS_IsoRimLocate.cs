using Universal_Lift_Structure;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimLocate
{
    internal static ULS_LogText.Part Source => ULS_LogLocate.Mod("Peren.IsoRim17");

    internal static ULS_LogText.Part Member(string target) => ULS_LogLocate.Member(Source, target);

    internal static ULS_LogText.Part Site(string method, ULS_LogText.Part site) => ULS_LogLocate.Site(Source, method, site);
}
