namespace Universal_Lift_Structure;

public class ULS_ControllerPowerExtension : DefModExtension
{
    public float idlePower;

    public const float DefaultLiftPowerBase = 100f;
    public float liftPowerBase = DefaultLiftPowerBase;

    public const float DefaultBoostPowerExponent = 3.32f;
    public float boostPowerExponent = DefaultBoostPowerExponent;
}
