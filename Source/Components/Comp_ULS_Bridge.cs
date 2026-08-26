namespace Universal_Lift_Structure;

// 桥版升降控制器附带的「桥地形开关」行为：raise 开始铺桥、lower 完成撤桥
// 桥地形属 foundation 层：判定用 FoundationAt、撤除用 RemoveTopLayer；原地形留在 topGrid 会自动露出，禁止 SetTerrain 写回水面
public class CompProperties_ULS_Bridge : CompProperties
{
    public CompProperties_ULS_Bridge()
    {
        compClass = typeof(Comp_ULS_Bridge);
    }
}


public class Comp_ULS_Bridge : ThingComp
{
    // 新建造完成时进入桥铺设态；读档时地形已由存档恢复，不覆盖
    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);

        if (!respawningAfterLoad)
        {
            EnsureBridgeLaid();
        }
    }


    // 控制器离开地图时兜底撤桥
    // 真摧毁（KillFinalize / Deconstruct / FailConstruction）额外级联摧毁同格 edifice：控制器与其升起态的墙是一个整体，返还口径与 DestroyStored 对齐（走 Deconstruct）
    // 转场 / 卸图（Vanish / WillReplace 等）只撤桥，勿级联
    public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
    {
        base.PostDeSpawn(map, mode);

        if (map == null)
        {
            return;
        }

        IntVec3 pos = parent.Position;
        if (!pos.InBounds(map))
        {
            return;
        }

        bool isRealDestroy = mode is DestroyMode.KillFinalize
                                  or DestroyMode.Deconstruct
                                  or DestroyMode.FailConstruction;
        if (isRealDestroy)
        {
            Building edifice = pos.GetEdifice(map);
            if (edifice != null && edifice != parent && !edifice.Destroyed)
            {
                edifice.Destroy(DestroyMode.Deconstruct);
            }
        }

        TerrainGrid grid = map.terrainGrid;
        if (grid != null && grid.FoundationAt(pos) == ULS_TerrainDefOf.ULS_LiftBridge)
        {
            grid.RemoveTopLayer(pos, doLeavings: false);
        }
    }


    // raise 开始钩子：由 Building_WallController_LiftProcess.BeginLiftProcess 调用
    // 必须早于收纳物 spawn，否则重型建筑因 terrain affordance 不足 spawn 失败
    public void OnRaiseStarted(Building_WallController controller)
    {
        EnsureBridgeLaid();
    }


    // lower 完成钩子：由 Building_WallController_LiftProcess.TickLiftProcess 在 Lowering 完成时调用
    public void OnLowerCompleted(Building_WallController controller)
    {
        RemoveBridgeIfPresent();
    }


    // 升降非正常结束（断电回滚 / 清过程）后按收纳态同步桥地形
    public void SyncToStoredState()
    {
        if (parent is not Building_WallController controller)
        {
            return;
        }

        if (controller.HasStored)
        {
            RemoveBridgeIfPresent();
            return;
        }

        EnsureBridgeLaid();
    }


    private void EnsureBridgeLaid()
    {
        Map map = parent.Map;
        if (map == null)
        {
            return;
        }

        IntVec3 pos = parent.Position;
        if (!pos.InBounds(map))
        {
            return;
        }

        TerrainGrid grid = map.terrainGrid;
        if (grid == null || grid.FoundationAt(pos) == ULS_TerrainDefOf.ULS_LiftBridge)
        {
            return;
        }

        grid.SetTerrain(pos, ULS_TerrainDefOf.ULS_LiftBridge);
    }


    private void RemoveBridgeIfPresent()
    {
        Map map = parent.Map;
        if (map == null)
        {
            return;
        }

        IntVec3 pos = parent.Position;
        if (!pos.InBounds(map))
        {
            return;
        }

        TerrainGrid grid = map.terrainGrid;
        if (grid == null || grid.FoundationAt(pos) != ULS_TerrainDefOf.ULS_LiftBridge)
        {
            return;
        }

        grid.RemoveTopLayer(pos, doLeavings: false);
    }
}
