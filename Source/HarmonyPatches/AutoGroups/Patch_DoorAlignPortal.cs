namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(DoorUtility), "AlignQualityAgainst")]
public static class Patch_DoorAlignPortal
{
    public static void Postfix(IntVec3 c, IntVec3 offset, Map map, ref int __result)
    {
        if (__result != 0 || ULS_PortalCellReads.PortalAt(c + offset, map) == null)
        {
            return;
        }

        IntVec3 opposite = c - offset;
        bool doorOpposite = opposite.InBounds(map) && ULS_PortalCellReads.DoorOrPortal(opposite, map) != null;
        __result = doorOpposite ? 5 : 1;
    }
}
