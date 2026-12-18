namespace Universal_Lift_Structure;

[DefOf]
public static class ULS_JobDefOf
{
    static ULS_JobDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(ULS_JobDefOf));
    }

    public static JobDef ULS_OperateLiftController;
    public static JobDef ULS_ExpandTray;
    public static JobDef ULS_RemoveTray;
}
