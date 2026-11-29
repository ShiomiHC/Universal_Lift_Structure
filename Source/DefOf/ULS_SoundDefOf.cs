namespace Universal_Lift_Structure;

[DefOf]
public static class ULS_SoundDefOf
{
    static ULS_SoundDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(ULS_SoundDefOf));
    }

    public static SoundDef ULS_Lift_Start;

    public static SoundDef ULS_Lift_End;

    public static SoundDef ULS_Lift_Ambience;
}
