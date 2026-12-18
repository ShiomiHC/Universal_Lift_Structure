using System.Text.RegularExpressions;

namespace Universal_Lift_Structure;

internal sealed class ULS_RenameableTray(Map map, int id, int tray) : IRenameable
{
    public string RenamableLabel
    {
        get => ULS_GroupTrays.DisplayName(map, id, tray);
        set => ULS_GroupTrays.Rename(map, id, tray, value);
    }

    public string BaseLabel => RenamableLabel;
    public string InspectLabel => RenamableLabel;
    internal string DefaultName => ULS_GroupTrays.DefaultName(tray);
}

internal sealed class Dialog_ULS_RenameTray(ULS_RenameableTray tray) : Dialog_Rename<ULS_RenameableTray>(tray)
{
    private static readonly Regex ValidNameRegex = new(@"^[\p{L}0-9 '\-]*\z");

    protected override AcceptanceReport NameIsValid(string name)
    {
        string trimmed = name.Trim();
        if (trimmed.Length == 0 || trimmed == renaming.DefaultName) return true;
        return ValidNameRegex.IsMatch(name) ? true : "InvalidName".Translate();
    }
}
