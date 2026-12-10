using System.Reflection;

namespace Universal_Lift_Structure;

[Flags]
internal enum ULS_OwnDraw : byte
{
    None = 0,

    Print = 1,

    Draw = 2
}

internal static class ULS_OwnDrawers
{
    private static readonly Dictionary<Type, ULS_OwnDraw> byType = new();

    internal static bool IsEmpty => byType.Count == 0;

    internal static void Clear()
    {
        byType.Clear();
    }

    internal static ULS_OwnDraw Of(ThingWithComps thing)
    {
        if (thing.def.category == ThingCategory.Item)
        {
            return ULS_OwnDraw.None;
        }

        ULS_OwnDraw own = OfComps(thing) | OfType(thing.GetType());
        if (thing.def.dontPrint)
        {
            own |= ULS_OwnDraw.Print;
        }

        return own & Drawn(thing.def.drawerType);
    }

    internal static ULS_OwnDraw OfComps(ThingWithComps thing)
    {
        ULS_OwnDraw own = ULS_OwnDraw.None;
        List<ThingComp> comps = thing.AllComps;
        for (int i = 0; i < comps.Count; i++)
        {
            own |= OfType(comps[i].GetType());
        }

        return own & Drawn(thing.def.drawerType);
    }

    internal static ULS_OwnDraw OfComp(ThingComp comp) => OfType(comp.GetType());

    private static ULS_OwnDraw Drawn(DrawerType drawer) => drawer switch
    {
        DrawerType.MapMeshOnly => ULS_OwnDraw.Print,
        DrawerType.RealtimeOnly => ULS_OwnDraw.Draw,
        DrawerType.MapMeshAndRealTime => ULS_OwnDraw.Print | ULS_OwnDraw.Draw,
        _ => ULS_OwnDraw.None
    };

    private static ULS_OwnDraw OfType(Type type)
    {
        if (!byType.TryGetValue(type, out ULS_OwnDraw own))
        {
            own = typeof(ThingComp).IsAssignableFrom(type) ? ResolveComp(type) : ResolveThing(type);
            byType[type] = own;
        }

        return own;
    }

    private static ULS_OwnDraw ResolveComp(Type type)
    {
        ULS_OwnDraw own = ULS_OwnDraw.None;
        if (Overrides(type, nameof(ThingComp.DontDrawParent), typeof(ThingComp)))
        {
            own = ULS_OwnDraw.Print | ULS_OwnDraw.Draw;
        }

        if (Overrides(type, nameof(ThingComp.PostPrintOnto), typeof(ThingComp), typeof(CompPower)))
        {
            own |= ULS_OwnDraw.Print;
        }

        if (!typeof(CompFireOverlayBase).IsAssignableFrom(type) &&
            (Overrides(type, nameof(ThingComp.PostDraw), typeof(ThingComp)) ||
             Overrides(type, nameof(ThingComp.DrawAt), typeof(ThingComp))))
        {
            own |= ULS_OwnDraw.Draw;
        }

        return own;
    }

    private static ULS_OwnDraw ResolveThing(Type type)
    {
        ULS_OwnDraw own = ULS_OwnDraw.None;
        if (Overrides(type, nameof(Thing.Print), typeof(Thing), typeof(ThingWithComps)))
        {
            own |= ULS_OwnDraw.Print;
        }

        if (Overrides(type, "DrawAt", typeof(Thing), typeof(ThingWithComps), typeof(Building_TurretGun)) ||
            Overrides(type, nameof(Thing.DynamicDrawPhaseAt), typeof(Thing)))
        {
            own |= ULS_OwnDraw.Draw;
        }

        return own;
    }

    private static bool Overrides(Type type, string name, params Type[] plain)
    {
        for (Type current = type; current != null; current = current.BaseType)
        {
            if (current.GetMember(name, MemberTypes.Method,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Length > 0)
            {
                return !plain.Contains(current);
            }
        }

        return false;
    }
}
