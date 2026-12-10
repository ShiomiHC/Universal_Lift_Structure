namespace Universal_Lift_Structure;

public class Command_ULS_DisableGroup : Command_Toggle
{
    private static int latchedFrame = -1;
    private static bool latchedTarget;

    private readonly Func<bool> disabledGetter;
    private readonly string roofHintDisabled;
    private readonly string roofHintNotDisabled;

    public Command_ULS_DisableGroup(Func<bool> disabledGetter, Action<bool> setDisabled,
        string roofSupportStructureName = null)
    {
        this.disabledGetter = disabledGetter;
        if (!string.IsNullOrEmpty(roofSupportStructureName))
        {
            roofHintDisabled = "\n" + "ULS_Gizmo_Group_DisabledRoofSupport_Desc".Translate(roofSupportStructureName).ToString();
            roofHintNotDisabled = "\n" + "ULS_Gizmo_Group_NotDisabledRoofSupport_Desc".Translate(roofSupportStructureName).ToString();
        }

        defaultLabel = "ULS_Gizmo_Group_AllowLift".Translate();
        icon = TexCommand.ForbidOff;
        hotKey = KeyBindingDefOf.Command_ItemForbid;
        activateIfAmbiguous = false;
        isActive = () => !disabledGetter();
        toggleAction = () => setDisabled(latchedTarget);
    }

    public override string Desc => disabledGetter()
        ? "ULS_Gizmo_Group_Disabled_Desc".Translate().ToString() + roofHintDisabled
        : "ULS_Gizmo_Group_NotDisabled_Desc".Translate().ToString() + roofHintNotDisabled;

    public override void ProcessInput(Event ev)
    {
        if (RealTime.frameCount != latchedFrame)
        {
            latchedFrame = RealTime.frameCount;
            latchedTarget = !disabledGetter();
        }

        base.ProcessInput(ev);
    }

    internal static string RoofSupportStructureLabel(Map map, int groupId)
    {
        ULS_ControllerGroupMapComponent groupComp = map?.GetComponent<ULS_ControllerGroupMapComponent>();
        if (groupComp == null || groupId < 1 ||
            !groupComp.TryGetGroupControllerCells(groupId, out ULS_ReadOnlyListView<IntVec3> cells))
        {
            return null;
        }

        for (int i = 0; i < cells.Count; i++)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cells[i], out _))
            {
                continue;
            }

            Building raised = map.edificeGrid[cells[i]];
            if (raised?.def?.holdsRoof == true)
            {
                return raised.LabelCap.ToString();
            }
        }

        return null;
    }
}
