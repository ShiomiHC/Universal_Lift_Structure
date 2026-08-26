namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(SelectionDrawer), nameof(SelectionDrawer.DrawSelectionOverlays))]
public static class Patch_SelectionDrawer_DrawSelectionOverlays
{
    private static readonly List<IntVec3> TmpFillCells = new();
    private static readonly List<Matrix4x4> TmpFillMatrices = new();

    private static readonly List<int> TmpGroupIds = new();

    private readonly struct OverlaySlice
    {
        public readonly ULS_AutoGroupType FilterType;
        public readonly List<IntVec3> OverlayCells;

        public OverlaySlice(ULS_AutoGroupType filterType, List<IntVec3> overlayCells)
        {
            FilterType = filterType;
            OverlayCells = overlayCells;
        }
    }

    private static readonly List<OverlaySlice> TmpSlices = new();
    private static readonly List<IntVec3> CachedFriendlyCells = new();
    private static readonly List<IntVec3> CachedHostileCells = new();
    private static readonly List<IntVec3> CachedNeutralCells = new();
    private static int cachedStripeFingerprint;
    private static bool hasStripeCache;
    private static int scanCacheMapId;

    private sealed class ScanCache
    {
        public int membershipRevision;
        public int maxRadius;
        public List<IntVec3> scanCells;
    }

    private static readonly Dictionary<int, ScanCache> ScanCacheByGroupId = new();
    private static readonly HashSet<IntVec3> TmpScanSet = new();

    public static void Postfix()
    {
        if (Current.ProgramState is not ProgramState.Playing)
        {
            return;
        }

        if (Find.ScreenshotModeHandler.Active)
        {
            return;
        }

        UniversalLiftStructureSettings settings = UniversalLiftStructureMod.Settings;
        if (settings is null)
        {
            return;
        }

        bool overlayMaster = settings.enableOverlayDisplay;
        bool showFill = overlayMaster && settings.ShowControllerCell;
        bool showAutoProjection = overlayMaster && settings.showAutoGroupDetectionProjection;
        if (!showFill && !showAutoProjection)
        {
            return;
        }

        Map map = Find.CurrentMap;
        if (map is null || map.Disposed)
        {
            return;
        }

        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp is null)
        {
            return;
        }

        if (showFill)
        {
            HashSet<Building_WallController> allControllers = groupComp.GetAllControllers();
            if (allControllers is { Count: > 0 })
            {
                TmpFillCells.Clear();
                foreach (var controller in allControllers)
                {
                    if (controller == null || !controller.Spawned)
                    {
                        continue;
                    }

                    TmpFillCells.Add(controller.Position);
                }

                if (TmpFillCells.Count > 0)
                {
                    const float altOffset = 0.001f;
                    Color fillColor = new Color(0.98f, 0.97f, 0.96f, 0.35f);

                    Material fillMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Transparent, fillColor,
                        renderQueue: 2900);
                    fillMat.enableInstancing = true;

                    TmpFillMatrices.Clear();
                    foreach (var cell in TmpFillCells)
                    {
                        if (!cell.InBounds(map))
                        {
                            continue;
                        }

                        TmpFillMatrices.Add(Matrix4x4.TRS(
                            cell.ToVector3ShiftedWithAltitude(AltitudeLayer.MetaOverlays) +
                            new Vector3(0f, altOffset, 0f),
                            Quaternion.identity,
                            Vector3.one));
                    }

                    if (TmpFillMatrices.Count > 0)
                    {
                        Graphics.DrawMeshInstanced(MeshPool.plane10, 0, fillMat, TmpFillMatrices);
                    }
                }
            }
        }

        if (!showAutoProjection)
        {
            return;
        }

        ULS_AutoGroupMapComponent autoGroupComp = map.GetComponent<ULS_AutoGroupMapComponent>();
        if (autoGroupComp is null)
        {
            return;
        }

        TmpGroupIds.Clear();
        groupComp.GetAllGroupIds(TmpGroupIds);
        if (TmpGroupIds.Count <= 0)
        {
            return;
        }

        if (scanCacheMapId != map.uniqueID)
        {
            ScanCacheByGroupId.Clear();
            hasStripeCache = false;
            scanCacheMapId = map.uniqueID;
        }

        TmpSlices.Clear();
        int fingerprint = Mix(17, map.uniqueID);

        foreach (var groupId in TmpGroupIds)
        {
            if (groupId < 1)
            {
                continue;
            }

            if (!groupComp.TryGetGroupControllerCells(groupId, out List<IntVec3> groupCells) ||
                groupCells is not { Count: > 0 })
            {
                continue;
            }


            Building_WallController representative = null;
            foreach (var t in groupCells)
            {
                if (ULS_Utility.TryGetControllerAt(map, t, out Building_WallController c))
                {
                    representative = c;
                    break;
                }
            }

            if (representative == null)
            {
                continue;
            }

            ULS_AutoGroupMarker marker = representative.GetComp<ULS_AutoGroupMarker>();
            if (marker == null)
            {
                continue;
            }

            CompProperties_ULS_AutoGroupMarker props = marker.Props;
            int maxRadius = props.maxRadius;
            ULS_AutoGroupType filterType = autoGroupComp.GetOrInitGroupFilterType(groupId, props.autoGroupType);
            bool defense = autoGroupComp.IsDefenseMode(groupId);


            int membershipRevision = groupComp.GetMembershipRevision(groupId);
            if (!ScanCacheByGroupId.TryGetValue(groupId, out ScanCache cache) || cache == null)
            {
                cache = new ScanCache();
                ScanCacheByGroupId[groupId] = cache;
            }

            if (defense && (cache.scanCells == null || cache.scanCells.Count == 0 ||
                cache.membershipRevision != membershipRevision ||
                cache.maxRadius != maxRadius))
            {
                cache.membershipRevision = membershipRevision;
                cache.maxRadius = maxRadius;
                cache.scanCells = BuildScanCells(map, groupCells, maxRadius);
            }

            List<IntVec3> overlayCells = defense ? cache.scanCells : groupCells;
            if (overlayCells is not { Count: > 0 })
            {
                continue;
            }

            TmpSlices.Add(new OverlaySlice(filterType, overlayCells));
            fingerprint = Mix(fingerprint, groupId);
            fingerprint = Mix(fingerprint, membershipRevision);
            fingerprint = Mix(fingerprint, maxRadius);
            fingerprint = Mix(fingerprint, (int)filterType);
            fingerprint = Mix(fingerprint, defense ? 1 : 0);
        }

        if (!hasStripeCache || fingerprint != cachedStripeFingerprint)
        {
            CachedFriendlyCells.Clear();
            CachedHostileCells.Clear();
            CachedNeutralCells.Clear();
            for (int i = 0; i < TmpSlices.Count; i++)
            {
                OverlaySlice slice = TmpSlices[i];
                List<IntVec3> targetList = slice.FilterType switch
                {
                    ULS_AutoGroupType.Friendly => CachedFriendlyCells,
                    ULS_AutoGroupType.Hostile => CachedHostileCells,
                    ULS_AutoGroupType.Neutral => CachedNeutralCells,
                    _ => null
                };
                targetList?.AddRange(slice.OverlayCells);
            }

            cachedStripeFingerprint = fingerprint;
            hasStripeCache = true;
        }

        if (CachedFriendlyCells.Count > 0)
        {
            GenDraw.DrawDiagonalStripes(CachedFriendlyCells, new Color(0.25f, 1.00f, 0.25f, 0.22f), altOffset: 0.0020f);
        }

        if (CachedNeutralCells.Count > 0)
        {
            GenDraw.DrawDiagonalStripes(CachedNeutralCells, new Color(1.00f, 0.95f, 0.25f, 0.22f), altOffset: 0.0023f);
        }

        if (CachedHostileCells.Count > 0)
        {
            GenDraw.DrawDiagonalStripes(CachedHostileCells, new Color(1.00f, 0.25f, 0.25f, 0.22f), altOffset: 0.0026f);
        }
    }


    public static void ClearStaticCaches()
    {
        ScanCacheByGroupId.Clear();
        TmpSlices.Clear();
        CachedFriendlyCells.Clear();
        CachedHostileCells.Clear();
        CachedNeutralCells.Clear();
        hasStripeCache = false;
        scanCacheMapId = 0;
    }

    private static int Mix(int hash, int value)
    {
        unchecked
        {
            return hash * 31 + value;
        }
    }

    private static List<IntVec3> BuildScanCells(Map map, List<IntVec3> groupCells, int maxRadius)
    {
        if (maxRadius < 0) maxRadius = 0;

        TmpScanSet.Clear();
        if (groupCells != null)
        {
            foreach (var center in groupCells)
            {
                for (int dx = -maxRadius; dx <= maxRadius; dx++)
                {
                    for (int dz = -maxRadius; dz <= maxRadius; dz++)
                    {
                        IntVec3 cell = new IntVec3(center.x + dx, 0, center.z + dz);
                        if (cell.InBounds(map))
                        {
                            TmpScanSet.Add(cell);
                        }
                    }
                }
            }
        }

        return TmpScanSet.Count > 0 ? new List<IntVec3>(TmpScanSet) : null;
    }
}