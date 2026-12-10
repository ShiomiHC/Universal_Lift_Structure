namespace Universal_Lift_Structure;

[StaticConstructorOnStartup]
public static class ULS_GizmoTextures
{
    public static readonly Texture2D MergeGroups = ContentFinder<Texture2D>.Get("UI/Commands/LinkStorageSettings");
    public static readonly Texture2D SplitGroup = ContentFinder<Texture2D>.Get("UI/Commands/UnlinkStorageSettings");
    public static readonly Texture2D SetGroupId = ContentFinder<Texture2D>.Get("UI/GroupSetId");
    public static readonly Texture2D SetGroupIdTags = ContentFinder<Texture2D>.Get("UI/GroupSetIdTags");
    public static readonly Texture2D SetGroupIdDigits = ContentFinder<Texture2D>.Get("UI/GroupSetIdDigits");
    public static readonly Texture2D FilterCard = ContentFinder<Texture2D>.Get("UI/FilterCard");
    public static readonly Texture2D FilterCardBack = ContentFinder<Texture2D>.Get("UI/FilterCardBack");
    public static readonly Texture2D FilterCardFront = ContentFinder<Texture2D>.Get("UI/FilterCardFront");
    public static readonly Texture2D RaiseGroup = ContentFinder<Texture2D>.Get("UI/Up");
    public static readonly Texture2D LowerGroup = ContentFinder<Texture2D>.Get("UI/Down");
    public static readonly Texture2D SelectLinked = ContentFinder<Texture2D>.Get("UI/Commands/SelectAllLinked");
    public static readonly Texture2D LiftModeDoor = ContentFinder<Texture2D>.Get("UI/LiftModeDoor");
    public static readonly Texture2D LiftModeDetectRaise = ContentFinder<Texture2D>.Get("UI/LiftModeDetectRaise");
    public static readonly Texture2D LiftModeMixedDoor = ContentFinder<Texture2D>.Get("UI/LiftModeMixedDoor");
    public static readonly Texture2D LiftModeDetectLower = ContentFinder<Texture2D>.Get("UI/LiftModeDetectLower");
    public static readonly Texture2D LiftModeManual = ContentFinder<Texture2D>.Get("UI/LiftModeManual");
    public static readonly Texture2D LiftModeMixedDetect = ContentFinder<Texture2D>.Get("UI/LiftModeMixedDetect");
    public static readonly Texture2D DefaultMarkDoor = ContentFinder<Texture2D>.Get("UI/DefaultMarkDoor");
    public static readonly Texture2D DefaultMarkDetectRaise = ContentFinder<Texture2D>.Get("UI/DefaultMarkDetectRaise");
    public static readonly Texture2D DefaultMarkDetectLower = ContentFinder<Texture2D>.Get("UI/DefaultMarkDetectLower");
    public static readonly Texture2D CurrentMark = ContentFinder<Texture2D>.Get("UI/CurrentMark");
    public static readonly Texture2D PartialMark = ContentFinder<Texture2D>.Get("UI/PartialMark");
}