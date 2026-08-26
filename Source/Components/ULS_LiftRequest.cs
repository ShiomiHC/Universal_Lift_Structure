namespace Universal_Lift_Structure;

public enum ULS_LiftRequestType
{
    RaiseGroup,
    LowerGroup
}

public class ULS_LiftRequest : IExposable
{
    public ULS_LiftRequestType type;
    public Building_WallController controller;

    // 去重与执行都按组走；旧档缺这个键，消费时从 controller.ControllerGroupId 补
    public int groupId;

    // 请求发起格；与当前控制器位置不匹配则无效
    public IntVec3 startCell = IntVec3.Invalid;

    public ULS_LiftRequest()
    {
    }

    public ULS_LiftRequest(ULS_LiftRequestType type, Building_WallController controller, IntVec3 startCell,
        int groupId = 0)
    {
        this.type = type;
        this.controller = controller;
        this.startCell = startCell;
        this.groupId = groupId;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref type, "type");
        Scribe_References.Look(ref controller, "controller");
        Scribe_Values.Look(ref startCell, "startCell", IntVec3.Invalid);
        Scribe_Values.Look(ref groupId, "groupId", 0);
    }
}
