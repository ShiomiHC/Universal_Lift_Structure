using System.Text.RegularExpressions;

namespace Universal_Lift_Structure;

public sealed class Dialog_ULS_RenamePawnFilter : Dialog_Rename<ULS_PawnFilter>
{
    private static readonly Regex ValidNameRegex = new("^[\\p{L}0-9 '\\-]*$");

    private readonly Action<ULS_PawnFilter> onImported;

    public Dialog_ULS_RenamePawnFilter(ULS_PawnFilter filter, Action<ULS_PawnFilter> onImported) : base(filter)
    {
        if (filter.IsPreset)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_PawnFilter_PresetReadOnly", filter.uid));
        }

        this.onImported = onImported;
    }

    protected override AcceptanceReport NameIsValid(string name)
    {
        AcceptanceReport result = base.NameIsValid(name);
        if (!result.Accepted)
        {
            return result;
        }

        return ValidNameRegex.IsMatch(name) ? true : "InvalidName".Translate();
    }

    protected override void OnRenamed(string name)
    {
        if (!ULS_PawnFilters.IsInLibrary(renaming.uid))
        {
            ULS_PawnFilter imported = ULS_PawnFilters.EnsureEditable(renaming);
            imported.label = name;
            onImported?.Invoke(imported);
        }

        ULS_PawnFilters.NotifyChanged();
    }
}
