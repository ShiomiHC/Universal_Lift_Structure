namespace Universal_Lift_Structure;

public class ULS_LiftRequestMapComponent : MapComponent
{
    private List<ULS_LiftRequest> globalPendingRequests = new List<ULS_LiftRequest>();

    public ULS_LiftRequestMapComponent(Map map) : base(map)
    {
    }

    public bool HasPendingRequests => globalPendingRequests.Count > 0;

    // 添加请求并自动去重：同一组最多只有一个待处理请求；未编组的单格退回按控制器去重
    public void EnqueueRequest(ULS_LiftRequest request)
    {
        if (request == null || request.controller == null)
        {
            return;
        }

        globalPendingRequests ??= new List<ULS_LiftRequest>();

        int groupId = ResolveGroupId(request);
        for (int i = globalPendingRequests.Count - 1; i >= 0; i--)
        {
            ULS_LiftRequest existing = globalPendingRequests[i];
            bool duplicate = groupId >= 1
                ? ResolveGroupId(existing) == groupId
                : existing.controller == request.controller;
            if (duplicate)
            {
                globalPendingRequests.RemoveAt(i);
            }
        }

        globalPendingRequests.Add(request);
        // 勿在此调 UpdateLiftDesignation，调用方可能正在其中
    }

    // 旧档的请求没有 groupId 键，第一次消费时从控制器补上
    public static int ResolveGroupId(ULS_LiftRequest request)
    {
        if (request == null)
        {
            return 0;
        }

        if (request.groupId < 1 && request.controller != null)
        {
            request.groupId = request.controller.ControllerGroupId;
        }

        return request.groupId;
    }

    public bool HasRequestForGroup(int groupId)
    {
        return GetRequestForGroup(groupId) != null;
    }

    public ULS_LiftRequest GetRequestForGroup(int groupId)
    {
        if (globalPendingRequests == null || groupId < 1)
        {
            return null;
        }

        foreach (var request in globalPendingRequests)
        {
            if (ResolveGroupId(request) == groupId)
            {
                return request;
            }
        }

        return null;
    }

    public void RemoveRequestsForGroup(int groupId)
    {
        if (globalPendingRequests == null || groupId < 1)
        {
            return;
        }

        for (int i = globalPendingRequests.Count - 1; i >= 0; i--)
        {
            if (ResolveGroupId(globalPendingRequests[i]) == groupId)
            {
                globalPendingRequests.RemoveAt(i);
            }
        }
    }

    // 同组尚有成员时改指向新代表，勿吊住已离图 controller
    public void RepointGroupRequests(int groupId, Building_WallController newController)
    {
        if (globalPendingRequests == null || groupId < 1 || newController == null)
        {
            return;
        }

        foreach (var request in globalPendingRequests)
        {
            if (ResolveGroupId(request) == groupId)
            {
                request.controller = newController;
            }
        }
    }

    public void DequeueAllRequests(List<ULS_LiftRequest> outList)
    {
        if (outList == null || globalPendingRequests == null)
        {
            return;
        }

        outList.Clear();
        outList.AddRange(globalPendingRequests);
        globalPendingRequests.Clear();
    }

    // 从 Console 模式切换到 Interactive 模式时，丢弃所有未处理请求
    public void ClearAllRequests()
    {
        globalPendingRequests?.Clear();
    }

    public void RemoveRequestsForController(Building_WallController controller)
    {
        if (globalPendingRequests == null || controller == null)
        {
            return;
        }

        for (int i = globalPendingRequests.Count - 1; i >= 0; i--)
        {
            if (globalPendingRequests[i].controller == controller)
            {
                globalPendingRequests.RemoveAt(i);
            }
        }

        // 勿在此调 UpdateLiftDesignation，调用方可能正在其中
    }

    public bool HasRequestForController(Building_WallController controller)
    {
        if (globalPendingRequests == null || controller == null)
        {
            return false;
        }

        foreach (var request in globalPendingRequests)
        {
            if (request.controller == controller)
            {
                return true;
            }
        }

        return false;
    }

    public ULS_LiftRequest GetRequestForController(Building_WallController controller)
    {
        if (globalPendingRequests == null || controller == null)
        {
            return null;
        }

        foreach (var request in globalPendingRequests)
        {
            if (request.controller == controller)
            {
                return request;
            }
        }

        return null;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref globalPendingRequests, "globalPendingRequests", LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.PostLoadInit && globalPendingRequests == null)
        {
            globalPendingRequests = new List<ULS_LiftRequest>();
        }
    }
}
