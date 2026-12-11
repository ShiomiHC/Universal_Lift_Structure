namespace Universal_Lift_Structure;

public class SectionLayer_ULS_LoweredGhosts : SectionLayer
{
    public SectionLayer_ULS_LoweredGhosts(Section section)
        : base(section)
    {
        relevantChangeTypes = (ulong)ULS_MapMeshFlagDefOf.ULS_LoweredGhosts | (ulong)MapMeshFlagDefOf.Buildings |
                              (ulong)MapMeshFlagDefOf.FogOfWar;
        Dirty = true;
    }

    private bool submitting;

    public override bool Visible =>
        submitting ||
        !Find.ScreenshotModeHandler.Active &&
        ULS_OverlayLayers.AllGroupGhosts(ULS_OverlayLayers.ActiveAllGroups()) &&
        ViewMatches();

    internal virtual bool ViewMatches() => ULS_LiftPresenter.IsDefaultView(Map);

    internal virtual ULS_LiftPresenter PrintPresenter => ULS_LiftPresenter.Default;

    internal virtual int PrintStateKey => 0;

    private int printedStateKey;

    private readonly List<(Building_LiftController controller, int signature)> printed = new();

    private ULS_RefreshGate pollGate;

    private CellRect printedBounds;

    public override CellRect GetBoundaryRect() => printedBounds.IsEmpty ? section.CellRect : printedBounds;

    public override void Regenerate()
    {
        Dirty = false;
        ClearSubMeshes(MeshParts.All);
        printed.Clear();
        printedStateKey = PrintStateKey;
        ULS_LiftPresenter presenter = PrintPresenter;
        Map map = Map;
        CellRect rect = section.CellRect;
        printedBounds = rect;
        foreach (IntVec3 cell in rect)
        {
            if (!ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller))
            {
                continue;
            }

            printed.Add((controller, controller.LoweredGhostSignature()));
            if (cell.Fogged(map) || !controller.HasLoweredGhostContent)
            {
                continue;
            }

            ULS_MeshDraw.printInto = this;
            try
            {
                controller.DrawLoweredGhostWith(presenter);
            }
            finally
            {
                ULS_MeshDraw.printInto = null;
            }
        }

        EncapsulatePrintedVerts();
        FinalizeMesh(MeshParts.All);
    }

    private void EncapsulatePrintedVerts()
    {
        CellRect rect = section.CellRect;
        float minX = rect.minX, minZ = rect.minZ, maxX = rect.maxX + 1, maxZ = rect.maxZ + 1;
        foreach (LayerSubMesh subMesh in subMeshes)
        {
            foreach (Vector3 vert in subMesh.verts)
            {
                minX = Math.Min(minX, vert.x);
                minZ = Math.Min(minZ, vert.z);
                maxX = Math.Max(maxX, vert.x);
                maxZ = Math.Max(maxZ, vert.z);
            }
        }

        printedBounds = CellRect.FromLimits((int)MathF.Floor(minX), (int)MathF.Floor(minZ),
            (int)MathF.Ceiling(maxX) - 1, (int)MathF.Ceiling(maxZ) - 1);
    }

    public override void DrawLayer()
    {
        if (!Visible)
        {
            return;
        }

        if (Dirty)
        {
            section.RegenerateSingleLayer(this);
        }

        CellRect rect = section.CellRect;
        pollGate ??= new ULS_RefreshGate(rect.minX / Section.Size * 7 + rect.minZ / Section.Size * 131);
        if (PrintStateKey != printedStateKey || pollGate.Due(fast: false) && SignaturesChanged())
        {
            DirtyAt(Map, new IntVec3(rect.minX, 0, rect.minZ));
        }

        submitting = true;
        try
        {
            base.DrawLayer();
        }
        finally
        {
            submitting = false;
        }
    }

    internal static void DirtyAt(Map map, IntVec3 cell)
    {
        if (map == null)
        {
            return;
        }

        map.GetComponent<ULS_ControllerGroupMapComponent>()?.BumpLoweredContent();
        map.mapDrawer.MapMeshDirty(cell, (ulong)ULS_MapMeshFlagDefOf.ULS_LoweredGhosts, regenAdjacentCells: false,
            regenAdjacentSections: false);
    }

    private bool SignaturesChanged()
    {
        for (int i = 0; i < printed.Count; i++)
        {
            (Building_LiftController controller, int signature) = printed[i];
            if (!controller.Spawned || controller.LoweredGhostSignature() != signature)
            {
                return true;
            }
        }

        return false;
    }
}
