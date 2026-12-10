using RimWorld.Planet;

namespace Universal_Lift_Structure;

public partial class ULS_ControllerGroupMapComponent
{
    private struct IntentIconAnchor
    {
        public int membershipRevision;
        public IntVec3 issuerCell;
        public IntVec3 cell;
    }

    private readonly Dictionary<int, IntentIconAnchor> intentIconAnchorByGroupId = new();

    private static Designation intentIconDesignation;

    private void DrawIntentIcons()
    {
        if (Find.CurrentMap != map || WorldRendererUtility.WorldRendered ||
            UniversalLiftStructureMod.Settings is not { liftControlMode: not ULS_LiftControlMode.Remote })
        {
            return;
        }

        using var _groupIds = new PooledList<int>(out var groupIds);
        CollectIntentIconGroups(groupIds);
        foreach (int groupId in groupIds)
        {
            IntVec3 anchor = GetIntentIconAnchor(groupId);
            if (!anchor.IsValid)
            {
                continue;
            }

            intentIconDesignation ??= new Designation(anchor, ULS_DesignationDefOf.ULS_PendingIntent);
            intentIconDesignation.target = anchor;
            intentIconDesignation.DesignationDraw();
        }
    }

    internal void CollectIntentIconGroups(List<int> outGroupIds)
    {
        outGroupIds.Clear();
        using var _wanted = new PooledList<int>(out var wantedGroupIds);
        Intents.CollectWantedGroupIds(wantedGroupIds);
        foreach (int groupId in wantedGroupIds)
        {
            if (Intents.HasPendingIntent(groupId))
            {
                outGroupIds.Add(groupId);
            }
        }
    }

    internal IntVec3 GetIntentIconAnchor(int groupId)
    {
        int revision = GetMembershipRevision(groupId);
        if (!Intents.TryGetIntentIssuerCell(groupId, out IntVec3 issuer))
        {
            issuer = IntVec3.Invalid;
        }

        if (intentIconAnchorByGroupId.TryGetValue(groupId, out IntentIconAnchor cached) &&
            cached.membershipRevision == revision && cached.issuerCell == issuer)
        {
            return cached.cell;
        }

        using var pooled = new PooledList<IntVec3>(out var cells);
        CopyGroupControllerCells(groupId, cells);
        if (cells.Count == 0)
        {
            intentIconAnchorByGroupId.Remove(groupId);
            return IntVec3.Invalid;
        }

        if (issuer.IsValid && cells.Contains(issuer))
        {
            intentIconAnchorByGroupId[groupId] = new IntentIconAnchor
            {
                membershipRevision = revision,
                issuerCell = issuer,
                cell = issuer
            };
            return issuer;
        }

        int minX = int.MaxValue, maxX = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
        foreach (IntVec3 cell in cells)
        {
            if (cell.x < minX) minX = cell.x;
            if (cell.x > maxX) maxX = cell.x;
            if (cell.z < minZ) minZ = cell.z;
            if (cell.z > maxZ) maxZ = cell.z;
        }

        float centerX = (minX + maxX) * 0.5f;
        float centerZ = (minZ + maxZ) * 0.5f;
        IntVec3 best = cells[0];
        float bestDistance = float.MaxValue;
        foreach (IntVec3 cell in cells)
        {
            float dx = cell.x - centerX;
            float dz = cell.z - centerZ;
            float distance = dx * dx + dz * dz;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = cell;
            }
        }

        intentIconAnchorByGroupId[groupId] = new IntentIconAnchor
        {
            membershipRevision = revision,
            issuerCell = issuer,
            cell = best
        };
        return best;
    }
}
