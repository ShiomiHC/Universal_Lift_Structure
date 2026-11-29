namespace Universal_Lift_Structure;

[DefOf]
public static class ULS_ThingDefOf
{
    static ULS_ThingDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(ULS_ThingDefOf));
    }

    public static ThingDef ULS_LiftConsole;

    public static ThingDef ULS_LiftController;

    public static ThingDef ULS_ShaftRuin;
    public static ThingDef ULS_ControllerContainer;
}
