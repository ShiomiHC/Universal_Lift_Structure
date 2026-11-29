namespace Universal_Lift_Structure;

public class StatPart_ULS_LoweredMarketValue : StatPart
{
    public override void TransformValue(StatRequest req, ref float val)
    {
        if (req is not { HasThing: true, Thing: Building_LiftController controller })
        {
            return;
        }

        float extra = controller.LoweredMarketValueIgnoreHp;
        if (extra > 0f)
        {
            val += extra;
        }
    }

    public override string ExplanationPart(StatRequest req)
    {
        return null;
    }
}