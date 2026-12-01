namespace Universal_Lift_Structure;

[Flags]
internal enum ULS_StaticCacheScope
{
    LiftsSettled = 1,
    GameTornDown = 2
}

internal static class ULS_StaticCaches
{
    private static readonly (string name, Action clear, Func<bool> isEmpty, ULS_StaticCacheScope scopes)[] Table =
    {
        ("ULS_LiftClipRenderer.ContactShadow",
            ULS_LiftClipRenderer.ClearContactShadowCache,
            () => ULS_LiftClipRenderer.IsContactShadowCacheEmpty,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftClipRenderer.LiftingShadow",
            ULS_LiftClipRenderer.ClearLiftingShadowCache,
            () => ULS_LiftClipRenderer.IsLiftingShadowCacheEmpty,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftClipRenderer.NeighborShadow",
            ULS_LiftClipRenderer.ClearNeighborShadowCache,
            () => ULS_LiftClipRenderer.IsNeighborShadowCacheEmpty,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftSunShadowDraw",
            ULS_LiftSunShadowDraw.ClearCache,
            () => ULS_LiftSunShadowDraw.IsEmpty,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftShadowBatch",
            ULS_LiftShadowBatch.ClearCache,
            () => ULS_LiftShadowBatch.IsEmpty,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftMergedMesh",
            ULS_LiftMergedMesh.ClearCache,
            () => ULS_LiftMergedMesh.IsEmpty,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftMeshKernel",
            ULS_LiftMeshKernel.Clear,
            () => ULS_LiftMeshKernel.IsEmpty,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftDrawPlan.SharedShapes",
            ULS_LiftDrawPlan.ClearSharedShapes,
            () => ULS_LiftDrawPlan.IsSharedShapesEmpty,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftPresenter",
            ULS_LiftPresenter.ClearAllCaches,
            () => ULS_LiftPresenter.AllCachesEmpty,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftPresenter.Persistent",
            ULS_LiftPresenter.ClearAllPersistentCaches,
            () => ULS_LiftPresenter.AllPersistentCachesEmpty,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_PlatformPawnDraw",
            ULS_PlatformPawnDraw.ClearStaticCaches,
            () => ULS_PlatformPawnDraw.IsEmpty,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_PlatformContentDraw",
            ULS_PlatformContentDraw.ClearStaticCaches,
            () => ULS_PlatformContentDraw.IsEmpty,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_PlatformContentDraw.RetiredPrintMeshes",
            ULS_PlatformContentDraw.DisposeAllRetiredPrintMeshes,
            () => ULS_PlatformContentDraw.IsRetiredPrintMeshesEmpty,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_ControllerFrame.SideSink",
            ULS_ControllerFrame.ClearSideSinkCache,
            () => ULS_ControllerFrame.IsSideSinkCacheEmpty,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_DeconstructNoticeBatch",
            ULS_DeconstructNoticeBatch.ClearStaticCaches,
            () => ULS_DeconstructNoticeBatch.IsEmpty,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_LowerRoofPreview",
            ULS_LowerRoofPreview.ClearStaticCaches,
            () => ULS_LowerRoofPreview.IsEmpty,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_MeshDraw.Submitted",
            ULS_MeshDraw.ClearSubmittedSet,
            () => ULS_MeshDraw.IsSubmittedSetEmpty,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_GroupDrawContext",
            ULS_GroupDrawContext.ClearShared,
            () => ULS_GroupDrawContext.IsSharedEmpty,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_ControllerCoverGlow",
            ULS_ControllerCoverGlow.ClearMeshCache,
            () => ULS_ControllerCoverGlow.IsEmpty,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_TransitCoverDraw",
            ULS_TransitCoverDraw.ClearMeshCache,
            () => ULS_TransitCoverDraw.IsEmpty,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_OverlayDraw.OverhangFlash",
            ULS_OverlayDraw.ClearOverhangFlashMaterials,
            () => ULS_OverlayDraw.IsOverhangFlashCacheEmpty,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftClipRenderer.PlatformShade",
            ULS_LiftClipRenderer.ClearPlatformShadeMaterials,
            () => ULS_LiftClipRenderer.IsPlatformShadeCacheEmpty,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftClipRenderer.PlantPlane",
            ULS_LiftClipRenderer.ClearPlantPlaneMeshes,
            () => ULS_LiftClipRenderer.IsPlantPlaneCacheEmpty,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_GhostRenderer",
            ULS_GhostRenderer.ClearGhostGraphicsCache,
            () => ULS_GhostRenderer.IsEmpty,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_TextureOpaqueBounds",
            ULS_TextureOpaqueBounds.ResetMemory,
            () => ULS_TextureOpaqueBounds.IsEmpty,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftDuration",
            ULS_LiftDuration.ClearCache,
            () => ULS_LiftDuration.IsEmpty,
            ULS_StaticCacheScope.GameTornDown)
    };

    internal static IReadOnlyList<string> RegisteredNames { get; } =
        Array.AsReadOnly(Array.ConvertAll(Table, row => row.name));

    internal static void Clear(ULS_StaticCacheScope scope)
    {
        for (int i = 0; i < Table.Length; i++)
        {
            if ((Table[i].scopes & scope) != 0)
            {
                Table[i].clear();
            }
        }
    }

    internal static bool AllEmpty(ULS_StaticCacheScope scope)
    {
        for (int i = 0; i < Table.Length; i++)
        {
            if ((Table[i].scopes & scope) != 0 && !Table[i].isEmpty())
            {
                return false;
            }
        }

        return true;
    }
}
