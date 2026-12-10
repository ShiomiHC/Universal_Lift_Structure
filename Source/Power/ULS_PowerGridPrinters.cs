using System.Reflection;

namespace Universal_Lift_Structure;

internal static class ULS_PowerGridPrinters
{
    private static readonly Dictionary<Type, bool> overrides = new();

    internal static bool IsEmpty => overrides.Count == 0;

    internal static void Clear()
    {
        overrides.Clear();
    }

    internal static bool Overrides(Type type)
    {
        if (overrides.TryGetValue(type, out bool result))
        {
            return result;
        }

        MethodInfo method = typeof(ThingComp).IsAssignableFrom(type)
            ? type.GetMethod(nameof(ThingComp.CompPrintForPowerGrid), BindingFlags.Instance | BindingFlags.Public)
            : type.GetMethod(nameof(ThingWithComps.PrintForPowerGrid), BindingFlags.Instance | BindingFlags.Public);
        result = method != null && method.DeclaringType != typeof(ThingComp) && method.DeclaringType != typeof(ThingWithComps);
        overrides[type] = result;
        return result;
    }
}
