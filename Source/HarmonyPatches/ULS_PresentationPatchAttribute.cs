namespace Universal_Lift_Structure;

[AttributeUsage(AttributeTargets.Class)]
internal sealed class ULS_PresentationPatchAttribute : Attribute
{
    internal Type FallbackHolder { get; }

    internal string FallbackField { get; }

    internal bool StaticAppearance { get; }

    public ULS_PresentationPatchAttribute()
    {
    }

    public ULS_PresentationPatchAttribute(string fallbackField)
    {
        FallbackField = fallbackField;
    }

    public ULS_PresentationPatchAttribute(Type fallbackHolder, string fallbackField)
    {
        FallbackHolder = fallbackHolder;
        FallbackField = fallbackField;
    }

    public ULS_PresentationPatchAttribute(bool staticAppearance)
    {
        StaticAppearance = staticAppearance;
    }
}
