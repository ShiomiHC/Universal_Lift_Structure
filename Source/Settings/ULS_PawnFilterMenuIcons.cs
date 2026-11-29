namespace Universal_Lift_Structure;

internal enum ULS_ChoiceMark
{
    None,
    Current,
    Partial
}

internal static class ULS_PawnFilterMenuIcons
{
    internal const float MarkSize = 16f;
    private const float MarkGap = 2f;

    internal static readonly ULS_PassageGroupKind[] DefaultKinds =
        { ULS_PassageGroupKind.Door, ULS_PassageGroupKind.DetectRaise, ULS_PassageGroupKind.DetectLower };

    internal static int ListMarkSlots(IEnumerable<ULS_PawnFilter> filters) =>
        filters.Select(f => MarksFor(f, DefaultKinds).Count).DefaultIfEmpty(0).Max();

    internal static List<(Texture2D icon, string tipKey)> MarksFor(ULS_PawnFilter filter,
        ICollection<ULS_PassageGroupKind> kinds)
    {
        List<(Texture2D icon, string tipKey)> marks = new();
        foreach (ULS_PassageGroupKind kind in DefaultKinds)
        {
            if (kinds.Contains(kind) && filter.uid == ULS_PawnFilters.DefaultUidFor(kind))
            {
                marks.Add(DefaultMarkOf(kind));
            }
        }

        return marks;
    }

    internal static (Texture2D icon, string tipKey) DefaultMarkOf(ULS_PassageGroupKind kind) => kind switch
    {
        ULS_PassageGroupKind.Door => (ULS_GizmoTextures.DefaultMarkDoor, "ULS_PawnFilter_DefaultMark_Door"),
        ULS_PassageGroupKind.DetectRaise => (ULS_GizmoTextures.DefaultMarkDetectRaise, "ULS_PawnFilter_DefaultMark_DetectRaise"),
        ULS_PassageGroupKind.DetectLower => (ULS_GizmoTextures.DefaultMarkDetectLower, "ULS_PawnFilter_DefaultMark_DetectLower"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, ULS_LogText.ThrowText("ULS_Log_Throw_Visual_PawnFilter_KindHasNoDefault"))
    };

    internal static Texture2D ChoiceIconOf(ULS_ChoiceMark choice) => choice switch
    {
        ULS_ChoiceMark.Current => ULS_GizmoTextures.CurrentMark,
        ULS_ChoiceMark.Partial => ULS_GizmoTextures.PartialMark,
        _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, ULS_LogText.ThrowText("ULS_Log_Throw_Visual_PawnFilter_UnselectedHasNoMark"))
    };

    internal static string ChoiceTipOf(ULS_ChoiceMark choice) =>
        choice == ULS_ChoiceMark.Partial ? "ULS_Gizmo_AutoGroup_PawnFilter_Partial_Desc".Translate().ToString() : null;

    internal static float SlotWidth(int slots, float size) => slots * (size + MarkGap);

    internal static void DrawMarks(float x, Rect row, List<(Texture2D icon, string tipKey)> marks, float size,
        bool tooltips)
    {
        foreach ((Texture2D icon, string tipKey) in marks)
        {
            Rect rect = new(x, row.y + (row.height - size) / 2f, size, size);
            GUI.DrawTexture(rect, icon);
            if (tooltips)
            {
                TooltipHandler.TipRegion(rect, tipKey.Translate());
            }

            x += size + MarkGap;
        }
    }
}
