using System.Reflection;

namespace Universal_Lift_Structure;

internal static class ULS_VisualBinding
{
    internal static T Delegate<T>(MethodInfo method, Action reportMissing) where T : System.Delegate
    {
        if (method == null)
        {
            reportMissing();
            return null;
        }

        try
        {
            return AccessTools.MethodDelegate<T>(method);
        }
        catch (ArgumentException)
        {
            reportMissing();
            return null;
        }
    }

    internal static AccessTools.FieldRef<TOwner, TField> FieldRef<TOwner, TField>(string name, Action reportMissing)
    {
        FieldInfo field = AccessTools.Field(typeof(TOwner), name);
        if (field != null && !field.IsStatic && field.FieldType == typeof(TField))
        {
            return AccessTools.FieldRefAccess<TOwner, TField>(field);
        }

        reportMissing();
        return null;
    }

    internal static AccessTools.FieldRef<TField> StaticFieldRef<TField>(Type owner, string name, Action reportMissing)
    {
        FieldInfo field = AccessTools.Field(owner, name);
        if (field != null && field.IsStatic && field.FieldType == typeof(TField))
        {
            return AccessTools.StaticFieldRefAccess<TField>(field);
        }

        reportMissing();
        return null;
    }
}
