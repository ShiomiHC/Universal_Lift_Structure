namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(GenConstruct), nameof(GenConstruct.GetAttachedBuildings))]
internal static class Patch_StructureTransit_Attachments
{
    [HarmonyPostfix]
    private static void Postfix(Thing thing, List<Thing> __result)
    {
        if (thing == null || __result == null || __result.Count == 0)
        {
            return;
        }

        if (!ReferenceEquals(ULS_StructureTransit.LoweringIn, thing))
        {
            return;
        }

        Building_LiftController holder = ULS_StructureTransit.LoweringInHolder;
        Map map = thing.Map;
        if (holder == null || map == null || holder.ControllerGroupId < 1 ||
            !map.GetComponent<ULS_ControllerGroupMapComponent>()
                .TryGetGroupControllerCells(holder.ControllerGroupId, out ULS_ReadOnlyListView<IntVec3> groupCells))
        {
            return;
        }

        using var _ = new PooledHashSet<IntVec3>(out var lowerCells);
        foreach (IntVec3 cell in groupCells)
        {
            lowerCells.Add(cell);
        }

        for (int i = __result.Count - 1; i >= 0; i--)
        {
            Thing attached = __result[i];
            if (attached.Spawned && ULS_LoweredContents.ShouldCollect(attached, lowerCells) &&
                ULS_StructureTransit.TryDeferDetachment(attached))
            {
                __result.RemoveAt(i);
            }
        }
    }
}
