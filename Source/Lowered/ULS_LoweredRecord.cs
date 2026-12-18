namespace Universal_Lift_Structure;

internal class ULS_LoweredRecord : IExposable
{
    private IThingHolder parentHolder;

    internal Thing thing;

    internal Rot4 rotation = Rot4.North;

    internal bool repairable;
    internal int repairMaxHp;
    internal bool needsRepair;

    internal bool drafted;

    internal Building_Bed bed;
    internal PawnPosture restPosture = PawnPosture.Standing;
    internal bool asleep;

    internal bool awakeRestJob;

    internal bool selfShutdown;
    internal Building_MechCharger mechCharger;

    internal float marketValueIgnoreHp;

    internal int loweredAtTick = -1;
    internal int spawnedTick = -1;

    internal int settledAtTick = -1;

    internal bool onPlantGrower;

    internal bool entityBreakout;

    internal int stowedTray = -1;

    internal List<IntVec3> stowedLinkMaskOffsets;
    internal List<byte> stowedLinkMaskValues;

    internal bool hasBedSettings;
    internal BedOwnerType bedForOwnerType = BedOwnerType.Colonist;
    internal bool bedMedical;

    internal List<Pawn> assignedPawns = new();

    internal bool hasStoragePriority;
    internal StoragePriority storagePriority = StoragePriority.Normal;
    internal StorageGroup storageGroup;
    internal StorageSettings storageGroupSettings;

    internal bool hasDeepDrill;
    internal float deepDrillProgress;
    internal float deepDrillYieldPct;

    internal bool drawPoseCaptured;
    internal PawnPosture drawPosture = PawnPosture.Standing;
    internal Rot4 drawFacing = Rot4.South;
    internal float drawBodyAngle;
    internal Vector3 drawBodyOffset;
    internal bool drawWeapon;
    internal bool drawCrawling;
    internal Vector3 drawCenterOffset = Vector3.zero;
    internal float drawScale = 1f;
    internal float drawExtraAngle;
    internal int drawLinkMask;

    internal ULS_PlatformContentDraw.CapturedPrint capturedPrint;

    public ULS_LoweredRecord(IThingHolder holder)
    {
        SetHolder(holder);
    }

    public void SetHolder(IThingHolder holder)
    {
        parentHolder = holder;
    }

    public IThingHolder ParentHolder => parentHolder;

    public void ExposeData()
    {
        Scribe_References.Look(ref thing, "thing");
        Scribe_Values.Look(ref rotation, "rotation", Rot4.North);
        Scribe_Values.Look(ref drafted, "drafted");
        Scribe_References.Look(ref bed, "bed");
        Scribe_Values.Look(ref restPosture, "restPosture", PawnPosture.Standing);
        Scribe_Values.Look(ref asleep, "asleep");
        Scribe_Values.Look(ref awakeRestJob, "awakeRestJob");
        Scribe_Values.Look(ref selfShutdown, "selfShutdown");
        Scribe_References.Look(ref mechCharger, "mechCharger");
        Scribe_Values.Look(ref marketValueIgnoreHp, "marketValueIgnoreHp");
        Scribe_Values.Look(ref loweredAtTick, "loweredAtTick", -1);
        Scribe_Values.Look(ref spawnedTick, "spawnedTick", -1);
        Scribe_Values.Look(ref settledAtTick, "settledAtTick", -1);
        Scribe_Values.Look(ref onPlantGrower, "onPlantGrower");
        Scribe_Values.Look(ref entityBreakout, "entityBreakout");
        Scribe_Values.Look(ref stowedTray, "stowedTray", -1);
        Scribe_Collections.Look(ref stowedLinkMaskOffsets, "stowedLinkMaskOffsets", LookMode.Value);
        Scribe_Collections.Look(ref stowedLinkMaskValues, "stowedLinkMaskValues", LookMode.Value);
        Scribe_Values.Look(ref hasBedSettings, "hasBedSettings");
        Scribe_Values.Look(ref bedForOwnerType, "bedForOwnerType", BedOwnerType.Colonist);
        Scribe_Values.Look(ref bedMedical, "bedMedical");
        Scribe_Collections.Look(ref assignedPawns, "assignedPawns", LookMode.Reference);
        Scribe_Values.Look(ref hasStoragePriority, "hasStoragePriority");
        Scribe_Values.Look(ref storagePriority, "storagePriority", StoragePriority.Normal);
        Scribe_References.Look(ref storageGroup, "storageGroup");
        Scribe_Deep.Look(ref storageGroupSettings, "storageGroupSettings");
        Scribe_Values.Look(ref hasDeepDrill, "hasDeepDrill");
        Scribe_Values.Look(ref deepDrillProgress, "deepDrillProgress");
        Scribe_Values.Look(ref deepDrillYieldPct, "deepDrillYieldPct");
        Scribe_Values.Look(ref drawPoseCaptured, "drawPoseCaptured");
        Scribe_Values.Look(ref drawPosture, "drawPosture", PawnPosture.Standing);
        Scribe_Values.Look(ref drawFacing, "drawFacing", Rot4.South);
        Scribe_Values.Look(ref drawBodyAngle, "drawBodyAngle");
        Scribe_Values.Look(ref drawBodyOffset, "drawBodyOffset");
        Scribe_Values.Look(ref drawWeapon, "drawWeapon");
        Scribe_Values.Look(ref drawCrawling, "drawCrawling");
        Scribe_Values.Look(ref drawCenterOffset, "drawCenterOffset", Vector3.zero);
        Scribe_Values.Look(ref drawScale, "drawScale", 1f);
        Scribe_Values.Look(ref drawExtraAngle, "drawExtraAngle");
        Scribe_Values.Look(ref drawLinkMask, "drawLinkMask");

        if (Scribe.mode != LoadSaveMode.PostLoadInit)
        {
            return;
        }

        assignedPawns ??= new List<Pawn>();
        assignedPawns.RemoveAll(pawn => pawn == null);

        if (stowedTray < -1)
        {
            ULS_LogText.Report("ULS_Log_Warning_Save_LoweredRecord_StowedTrayInvalid", thing, stowedTray);
            stowedTray = -1;
        }
    }
}
