namespace Universal_Lift_Structure;

[Flags]
internal enum ULS_StaticCacheScope
{
    LiftsSettled = 1,
    GameTornDown = 2
}

internal sealed class ULS_MapForgetRule
{
    internal readonly Action<ULS_MapForget> forget;

    internal readonly Func<Map, bool> holds;

    private ULS_MapForgetRule(Action<ULS_MapForget> forget, Func<Map, bool> holds)
    {
        this.forget = forget;
        this.holds = holds;
    }

    internal static readonly ULS_MapForgetRule HoldsNoMap = new ULS_MapForgetRule(null, null);

    internal static ULS_MapForgetRule Forget(Action<ULS_MapForget> forget)
    {
        return new ULS_MapForgetRule(forget, null);
    }

    internal static ULS_MapForgetRule WholeRowOf(Func<Map, bool> holds)
    {
        return new ULS_MapForgetRule(null, holds);
    }
}

internal static class ULS_StaticCaches
{
    private static readonly (string name, Action clear, Func<bool> isEmpty, ULS_MapForgetRule forget, ULS_StaticCacheScope scopes)[] Table =
    {
        ("ULS_LiftClipRenderer.ContactShadow",
            ULS_LiftClipRenderer.ClearContactShadowCache,
            () => ULS_LiftClipRenderer.IsContactShadowCacheEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftClipRenderer.LiftingShadow",
            ULS_LiftClipRenderer.ClearLiftingShadowCache,
            () => ULS_LiftClipRenderer.IsLiftingShadowCacheEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftClipRenderer.NeighborShadow",
            ULS_LiftClipRenderer.ClearNeighborShadowCache,
            () => ULS_LiftClipRenderer.IsNeighborShadowCacheEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftSunShadowDraw",
            ULS_LiftSunShadowDraw.ClearCache,
            () => ULS_LiftSunShadowDraw.IsEmpty,
            ULS_MapForgetRule.Forget(ULS_LiftSunShadowDraw.ForgetMap),
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftShadowBatch",
            ULS_LiftShadowBatch.ClearCache,
            () => ULS_LiftShadowBatch.IsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftMergedMesh",
            ULS_LiftMergedMesh.ClearCache,
            () => ULS_LiftMergedMesh.IsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_InstancedShaders.Materials",
            ULS_InstancedShaders.ClearMaterials,
            () => ULS_InstancedShaders.MaterialsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftPartBatch",
            ULS_LiftPartBatch.ClearCache,
            () => ULS_LiftPartBatch.IsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftMeshKernel",
            ULS_LiftMeshKernel.Clear,
            () => ULS_LiftMeshKernel.IsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftDrawPlan.SharedShapes",
            ULS_LiftDrawPlan.ClearSharedShapes,
            () => ULS_LiftDrawPlan.IsSharedShapesEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftPresenter",
            ULS_LiftPresenter.ClearAllCaches,
            () => ULS_LiftPresenter.AllCachesEmpty,
            ULS_MapForgetRule.Forget(ULS_LiftPresenter.ForgetMapAllCaches),
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftPresenter.Persistent",
            ULS_LiftPresenter.ClearAllPersistentCaches,
            () => ULS_LiftPresenter.AllPersistentCachesEmpty,
            ULS_MapForgetRule.Forget(ULS_LiftPresenter.ForgetMapAllPersistentCaches),
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_PlatformPawnDraw",
            ULS_PlatformPawnDraw.ClearStaticCaches,
            () => ULS_PlatformPawnDraw.IsEmpty,
            ULS_MapForgetRule.WholeRowOf(ULS_PlatformPawnDraw.HoldsMap),
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_PlatformContentDraw.RetiredPrintMeshes",
            ULS_PlatformContentDraw.DisposeAllRetiredPrintMeshes,
            () => ULS_PlatformContentDraw.IsRetiredPrintMeshesEmpty,
            ULS_MapForgetRule.Forget(ULS_PlatformContentDraw.ForgetMapCaptures),
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_ControllerFrame.SideSink",
            ULS_ControllerFrame.ClearSideSinkCache,
            () => ULS_ControllerFrame.IsSideSinkCacheEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("Patch_AutoGroupPathFollower.Holds",
            Patch_AutoGroupPathFollower.ClearHolds,
            () => Patch_AutoGroupPathFollower.HoldsEmpty,
            ULS_MapForgetRule.Forget(_ => Patch_AutoGroupPathFollower.ClearHolds()),
            ULS_StaticCacheScope.LiftsSettled | ULS_StaticCacheScope.GameTornDown),
        ("ULS_DeconstructNoticeBatch",
            ULS_DeconstructNoticeBatch.ClearStaticCaches,
            () => ULS_DeconstructNoticeBatch.IsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_LowerRoofPreview",
            ULS_LowerRoofPreview.ClearStaticCaches,
            () => ULS_LowerRoofPreview.IsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_GroupDrawContext",
            ULS_GroupDrawContext.ClearShared,
            () => ULS_GroupDrawContext.IsSharedEmpty,
            ULS_MapForgetRule.WholeRowOf(ULS_GroupDrawContext.HoldsMap),
            ULS_StaticCacheScope.GameTornDown),
        ("SectionLayer_ULS_ControllerGlow",
            SectionLayer_ULS_ControllerGlow.ClearLights,
            () => SectionLayer_ULS_ControllerGlow.LightsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_ControllerCoverGlow",
            ULS_ControllerCoverGlow.ClearMeshCache,
            () => ULS_ControllerCoverGlow.IsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_TransitCoverDraw",
            ULS_TransitCoverDraw.ClearMeshCache,
            () => ULS_TransitCoverDraw.IsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_OverlayDraw.OverhangFlash",
            ULS_OverlayDraw.ClearOverhangFlashMaterials,
            () => ULS_OverlayDraw.IsOverhangFlashCacheEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftClipRenderer.PlatformShade",
            ULS_LiftClipRenderer.ClearPlatformShadeMaterials,
            () => ULS_LiftClipRenderer.IsPlatformShadeCacheEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftClipRenderer.PlantPlane",
            ULS_LiftClipRenderer.ClearPlantPlaneMeshes,
            () => ULS_LiftClipRenderer.IsPlantPlaneCacheEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_GhostRenderer",
            ULS_GhostRenderer.ClearGhostGraphicsCache,
            () => ULS_GhostRenderer.IsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_TextureOpaqueBounds",
            ULS_TextureOpaqueBounds.ResetMemory,
            () => ULS_TextureOpaqueBounds.IsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_PowerGridPrinters",
            ULS_PowerGridPrinters.Clear,
            () => ULS_PowerGridPrinters.IsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_OwnDrawers",
            ULS_OwnDrawers.Clear,
            () => ULS_OwnDrawers.IsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftClipRenderer.OwnDrawFailed",
            ULS_LiftClipRenderer.ClearOwnDrawFailed,
            () => ULS_LiftClipRenderer.IsOwnDrawFailedEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_LiftDuration",
            ULS_LiftDuration.ClearCache,
            () => ULS_LiftDuration.IsEmpty,
            ULS_MapForgetRule.HoldsNoMap,
            ULS_StaticCacheScope.GameTornDown),
        ("ULS_MapComps.Hot",
            ULS_MapComps.ClearHot,
            () => ULS_MapComps.HotEmpty,
            ULS_MapForgetRule.Forget(ULS_MapComps.ForgetMap),
            ULS_StaticCacheScope.GameTornDown)
    };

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

    internal static void ForgetMap(Map map)
    {
        ULS_MapForget forget = new ULS_MapForget(map);
        for (int i = 0; i < Table.Length; i++)
        {
            ULS_MapForgetRule rule = Table[i].forget;
            if (rule.holds != null)
            {
                if (rule.holds(map))
                {
                    Table[i].clear();
                }
            }
            else
            {
                rule.forget?.Invoke(forget);
            }
        }
    }
}
