namespace Universal_Lift_Structure;

public class ULS_LegacyLiftRequestMapComponent : MapComponent
{
    private List<ULS_LegacyLiftRequest> globalPendingRequests = new List<ULS_LegacyLiftRequest>();

    public ULS_LegacyLiftRequestMapComponent(Map map) : base(map)
    {
    }

    public static int ResolveGroupId(ULS_LegacyLiftRequest request)
    {
        return request?.controller?.ControllerGroupId ?? 0;
    }

    internal void TakeLegacyRequests(List<ULS_LegacyLiftRequest> outList)
    {
        outList.Clear();
        if (globalPendingRequests == null)
        {
            return;
        }

        outList.AddRange(globalPendingRequests);
        globalPendingRequests.Clear();
    }

    internal void InjectLegacyRequestForTest(ULS_LegacyLiftRequest request)
    {
        if (request == null)
        {
            return;
        }

        globalPendingRequests ??= new List<ULS_LegacyLiftRequest>();
        globalPendingRequests.Add(request);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref globalPendingRequests, "globalPendingRequests", LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.PostLoadInit && globalPendingRequests == null)
        {
            globalPendingRequests = new List<ULS_LegacyLiftRequest>();
        }
    }
}
