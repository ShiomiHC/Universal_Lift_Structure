namespace Universal_Lift_Structure;

public class Graphic_ULS_ControllerLinked : Graphic_Linked
{
    public Graphic_ULS_ControllerLinked(Graphic subGraphic)
        : base(subGraphic)
    {
    }

    public override Graphic GetColoredVersion(Shader newShader, Color newColor, Color newColorTwo)
    {
        return new Graphic_ULS_ControllerLinked(subGraphic.GetColoredVersion(newShader, newColor, newColorTwo))
        {
            data = data
        };
    }

    public override void Print(SectionLayer layer, Thing thing, float extraRotation)
    {
        ULS_ControllerFrame.PrintController(layer, (Building_LiftController)thing, this);
        if (ShadowGraphic != null)
        {
            ShadowGraphic.Print(layer, thing, 0f);
        }
    }

    public override bool ShouldLinkWith(IntVec3 c, Thing parent)
    {
        return base.ShouldLinkWith(c, parent) &&
               parent is Building_LiftController self &&
               ULS_Utility.TryGetControllerAt(parent.Map, c, out Building_LiftController other) &&
               other.ControllerGroupId == self.ControllerGroupId;
    }
}
