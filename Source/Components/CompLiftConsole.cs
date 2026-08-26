namespace Universal_Lift_Structure;

public class CompProperties_LiftConsole : CompProperties
{
    public CompProperties_LiftConsole()
    {
        compClass = typeof(CompLiftConsole);
    }
}

public class CompLiftConsole : ThingComp
{
    private CompPowerTrader cachedPowerComp;

    public CompProperties_LiftConsole Props => (CompProperties_LiftConsole)props;

    // 代理 ULS_LiftRequestMapComponent 的全局积压状态；控制台本身不存储请求
    public bool HasPendingRequests
    {
        get
        {
            if (parent?.Map == null) return false;
            var mapComp = parent.Map.GetComponent<ULS_LiftRequestMapComponent>();
            return mapComp is { HasPendingRequests: true };
        }
    }

    public CompPowerTrader PowerTraderComp
    {
        get
        {
            cachedPowerComp ??= parent.GetComp<CompPowerTrader>();

            return cachedPowerComp;
        }
    }

    // JobDriver_FlickLiftStructure 完成时排空队列；升降由组预期决定，执行后不清预期
    public void NotifyFlicked()
    {
        Map map = parent?.Map;
        if (map == null)
        {
            return;
        }

        var mapComp = map.GetComponent<ULS_LiftRequestMapComponent>();
        ULS_ControllerGroupMapComponent groupComp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        if (mapComp == null || groupComp == null)
        {
            return;
        }

        using var _ = new PooledList<ULS_LiftRequest>(out var requestsToExecute);

        mapComp.DequeueAllRequests(requestsToExecute);

        foreach (var request in requestsToExecute)
        {
            int groupId = ULS_LiftRequestMapComponent.ResolveGroupId(request);
            if (groupId < 1)
            {
                continue;
            }

            groupComp.TryExecuteGroupIntent(groupId);
        }
    }
}
