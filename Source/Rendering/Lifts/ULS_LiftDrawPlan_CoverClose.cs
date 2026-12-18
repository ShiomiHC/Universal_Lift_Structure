namespace Universal_Lift_Structure;

internal sealed partial class ULS_LiftDrawPlan
{
    private sealed class CoverCloseGroup
    {
        internal ULS_LiftPartBatch.Slot slot;
        internal Mesh mesh;
        internal Material material;
        internal readonly List<Matrix4x4> frame = new();
    }

    private readonly List<CoverCloseGroup> coverCloseGroups = new();
    private readonly Dictionary<(ULS_LiftPartBatch.Slot slot, Mesh mesh, Material material), int> coverCloseGroupIndex =
        new();
    private readonly Mesh[] coverCloseCoverMeshes = new Mesh[ULS_ControllerCover.Kinds.Length];
    private readonly List<Rect> coverCloseRects = new();
    private int coverCloseGroupsUsed;

    private ULS_CoverCloseCache coverClose;
    private int coverCloseCacheSerial = int.MinValue;
    private int coverCloseBuiltSerial = int.MinValue;
    private int coverPass = int.MinValue;

    internal bool DrawCoverClose(ULS_GroupDrawContext context, CellRect viewRect)
    {
        if (context.members.Count == 0)
        {
            return false;
        }

        EnsureCurrent(context);
        EnsureCoverClose(context);
        Map map = context.map;
        float slide01 = context.coverSlide01;
        float altitude = ULS_ControllerFrame.CoverCloseAltitude;
        float plateOffset =
            ULS_ControllerFrame.CoverCloseQuantize(ULS_CoverCloseLayout.PlateOffsetAt(coverClose.plateTravel, slide01));
        ulong plateCoverPrint = PlateCoverPrint(context);
        ClearCoverCloseFrame();
        foreach (ULS_CoverCloseCache.Entry entry in coverClose.entries)
        {
            float south = entry.cell.z + plateOffset;
            int plateKeep = ULS_ControllerFrame.CoverClosePlateKeep(entry.northBound, south);
            if (plateKeep > 0)
            {
                coverCloseRects.Add(new Rect(entry.cell.x, south, 1f,
                    plateKeep / (float)ULS_ControllerFrame.CoverCloseSteps));
            }

            if (!ULS_GroupLiftDraw.CellDrawable(map, entry.member.def, entry.cell, viewRect))
            {
                continue;
            }

            float centerX = ULS_ControllerFrame.CoverCloseRibCenterX(entry.cell,
                ULS_CoverCloseLayout.RibOffsetAt(entry.reach, coverClose.ribReachMax, slide01));
            int ribKeep = ULS_ControllerFrame.CoverCloseRibKeep(entry.eastBound, centerX);
            if (ribKeep > 0)
            {
                AddCoverClose(ULS_LiftPartBatch.Slot.CoverRib, ULS_ControllerFrame.CoverCloseRibMesh(ribKeep),
                    entry.ribMaterial,
                    Matrix4x4.Translate(new Vector3(centerX, altitude - ULS_ControllerFrame.CoverCloseRibDrop,
                        entry.cell.z + 0.5f)));
            }

            if (plateKeep <= 0)
            {
                continue;
            }

            AddCoverClose(ULS_LiftPartBatch.Slot.CoverPlate, ULS_ControllerFrame.CoverClosePlateMesh(plateKeep),
                entry.plateMaterial,
                Matrix4x4.Translate(new Vector3(entry.cell.x + 0.5f, altitude, entry.cell.z + 0.5f + plateOffset)));
            Matrix4x4 seamMatrix = Matrix4x4.Translate(new Vector3(entry.cell.x + 0.5f,
                altitude + ULS_ControllerFrame.CoverCloseSeamLift, entry.cell.z + 0.5f + plateOffset));
            if (entry.seamMaterial != null)
            {
                AddCoverClose(ULS_LiftPartBatch.Slot.CoverPlateSeam, ULS_ControllerFrame.CoverClosePlateMesh(plateKeep),
                    entry.seamMaterial, seamMatrix);
            }

            if (entry.seamCornerMaterial != null)
            {
                AddCoverClose(ULS_LiftPartBatch.Slot.CoverPlateSeam, ULS_ControllerFrame.CoverClosePlateMesh(plateKeep),
                    entry.seamCornerMaterial, seamMatrix);
            }

            int count = CoverPlateCovers(map, entry, plateKeep, plateCoverPrint);
            if (count == 0)
            {
                continue;
            }

            Matrix4x4 coverMatrix = Matrix4x4.Translate(new Vector3(entry.cell.x + 0.5f,
                altitude + ULS_ControllerFrame.CoverCloseCoverLift, entry.cell.z + 0.5f + plateOffset));
            for (int i = 0; i < count; i++)
            {
                AddCoverClose(ULS_LiftPartBatch.Slot.CoverPlateCover, coverCloseCoverMeshes[i],
                    ULS_ControllerFrame.OverWater(entry.coverMaterials[i], entry.overWater), coverMatrix);
            }
        }

        for (int i = 0; i < coverCloseGroupsUsed; i++)
        {
            CoverCloseGroup group = coverCloseGroups[i];
            ULS_LiftPartBatch.Defer(group.slot, group.mesh, group.material, null, group.frame, 0f, null);
        }

        coverPass = ULS_GroupLiftDraw.PassSerial;
        return true;
    }

    internal bool TryCopyCoverCloseRects(List<Rect> into)
    {
        if (coverPass != ULS_GroupLiftDraw.PassSerial)
        {
            return false;
        }

        into.Clear();
        into.AddRange(coverCloseRects);
        return true;
    }

    private void EnsureCoverClose(ULS_GroupDrawContext context)
    {
        ULS_CoverCloseCache cache = context.groupComp.RenderView.CoverCloseFor(context);
        if (ReferenceEquals(cache, coverClose) && cache.buildSerial == coverCloseCacheSerial &&
            coverCloseBuiltSerial == rebuildSerial)
        {
            return;
        }

        foreach (ULS_CoverCloseCache.Entry entry in cache.entries)
        {
            entry.coverSampled = false;
        }

        coverClose = cache;
        coverCloseCacheSerial = cache.buildSerial;
        coverCloseBuiltSerial = rebuildSerial;
    }

    private int CoverPlateCovers(Map map, ULS_CoverCloseCache.Entry entry, int keep, ulong plateCoverPrint)
    {
        if (entry.coverSampled && entry.coverPrint == plateCoverPrint)
        {
            bool hit = true;
            for (int i = 0; i < entry.coverCount; i++)
            {
                Mesh mesh = ULS_TransitCoverDraw.Refetch(
                    new ULS_TransitCoverDraw.CoverHandle(entry.coverKeys[i] with { keep = keep }));
                if (mesh == null)
                {
                    hit = false;
                    break;
                }

                coverCloseCoverMeshes[i] = mesh;
            }

            if (hit)
            {
                return entry.coverCount;
            }
        }

        int count = ULS_TransitCoverDraw.CollectCoverPlate(map, entry.member, entry.cell, entry.coverClass, keep);
        for (int i = 0; i < count; i++)
        {
            entry.coverKeys[i] = ULS_TransitCoverDraw.ResultHandles[i].key;
            entry.coverMaterials[i] = ULS_TransitCoverDraw.Results[i].material;
            coverCloseCoverMeshes[i] = ULS_TransitCoverDraw.Results[i].mesh;
        }

        entry.coverCount = count;
        entry.coverPrint = plateCoverPrint;
        entry.coverSampled = true;
        return count;
    }

    private static ulong PlateCoverPrint(ULS_GroupDrawContext context)
    {
        ulong hash = 14695981039346656037UL;
        foreach (Building_LiftController member in context.members)
        {
            for (int k = 0; k < ULS_ControllerCover.Kinds.Length; k++)
            {
                hash = Mix(hash, BitConverter.SingleToInt32Bits(ULS_ControllerCover.Kinds[k].plateOf(member)));
            }
        }

        return hash;
    }

    private void ClearCoverCloseFrame()
    {
        coverCloseRects.Clear();
        for (int i = 0; i < coverCloseGroupsUsed; i++)
        {
            coverCloseGroups[i].frame.Clear();
        }

        coverCloseGroupsUsed = 0;
        coverCloseGroupIndex.Clear();
    }

    private void AddCoverClose(ULS_LiftPartBatch.Slot slot, Mesh mesh, Material material, Matrix4x4 matrix)
    {
        if (!coverCloseGroupIndex.TryGetValue((slot, mesh, material), out int index))
        {
            index = coverCloseGroupsUsed++;
            if (index == coverCloseGroups.Count)
            {
                coverCloseGroups.Add(new CoverCloseGroup());
            }

            CoverCloseGroup fresh = coverCloseGroups[index];
            fresh.slot = slot;
            fresh.mesh = mesh;
            fresh.material = material;
            fresh.frame.Clear();
            coverCloseGroupIndex.Add((slot, mesh, material), index);
        }

        coverCloseGroups[index].frame.Add(matrix);
    }
}
