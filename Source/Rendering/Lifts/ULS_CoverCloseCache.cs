namespace Universal_Lift_Structure;

internal sealed class ULS_CoverCloseCache : IULS_CellReader
{
    internal sealed class Entry
    {
        internal IntVec3 cell;
        internal Building_LiftController member;
        internal float northBound;
        internal float reach;
        internal float eastBound;
        internal Material plateMaterial;
        internal Material seamMaterial;
        internal Material seamCornerMaterial;
        internal Material ribMaterial;
        internal bool overWater;
        internal readonly ULS_TransitCoverDraw.CoverPlateClass coverClass = new();

        internal bool coverSampled;
        internal ulong coverPrint;
        internal int coverCount;
        internal readonly ULS_TransitCoverDraw.MeshKey[] coverKeys =
            new ULS_TransitCoverDraw.MeshKey[ULS_ControllerCover.Kinds.Length];
        internal readonly Material[] coverMaterials = new Material[ULS_ControllerCover.Kinds.Length];
    }

    internal const ULS_CellChangeKind ReadKinds = ULS_CellChangeKind.Buildings | ULS_CellChangeKind.Things |
                                                  ULS_CellChangeKind.ControllerGlow | ULS_CellChangeKind.Terrain;

    internal bool valid;
    internal ulong membersPrint;

    internal int buildSerial;
    internal float plateTravel;
    internal float ribReachMax;
    internal readonly List<Entry> entries = new();

    private readonly List<ULS_CoverCloseCell> cells = new();
    private readonly Dictionary<IntVec3, Building_LiftController> members = new();
    private readonly ULS_TransitCoverDraw.CoverPlateClass groupClass = new();

    public void Invalidate(CellRect changed, ULS_CellChangeKind kind)
    {
        valid = false;
    }

    internal void Rebuild(ULS_GroupDrawContext context)
    {
        entries.Clear();
        members.Clear();
        foreach (Building_LiftController member in context.members)
        {
            members.Add(member.Position, member);
        }

        Map map = context.map;
        ULS_CoverCloseLayout.CollectStatic(context.memberCells, cells, out plateTravel, out ribReachMax);
        foreach (ULS_CoverCloseCell layout in cells)
        {
            Building_LiftController member = members[layout.cell];
            var entry = new Entry
            {
                cell = layout.cell,
                member = member,
                northBound = layout.northBound,
                reach = layout.reach,
                eastBound = layout.eastBound,
                ribMaterial = ULS_ControllerFrame.CoverCloseRibMaterial(member),
                overWater = ULS_ControllerFrame.OverWaterLook(member)
            };
            ULS_TransitCoverDraw.ClassifyCoverPlate(map, member, layout.cell, entry.coverClass);
            ULS_ControllerFrame.EdgeKind[] plateEdges = entry.coverClass.edges;
            ULS_ControllerFrame.CornerKind[] plateCorners = entry.coverClass.corners;
            if (member.ControllerGroupId != context.groupId)
            {
                ULS_ControllerFrame.ClassifyForCover(map, layout.cell, context.groupId, groupClass.edges,
                    groupClass.corners, groupClass.outerStart, groupClass.outerEnd);
                plateEdges = groupClass.edges;
                plateCorners = groupClass.corners;
            }

            entry.plateMaterial = ULS_ControllerFrame.CoverClosePlateMaterial(member, plateEdges);
            ULS_ControllerFrame.CoverCloseSeamMaterials(map, member, layout.cell, context.groupId, plateEdges,
                plateCorners, out entry.seamMaterial, out entry.seamCornerMaterial);
            entries.Add(entry);
        }

        cells.Clear();
        members.Clear();
        buildSerial++;
    }
}
