namespace Universal_Lift_Structure;

internal static partial class ULS_LiftSunShadowDraw
{
    private const string ParamsName = "_ULS_LiftSunShadowParams";
    private const string MaskName = "_ULS_LiftSunShadowMask";
    private static readonly int ParamsId = Shader.PropertyToID(ParamsName);
    private static readonly int MaskId = Shader.PropertyToID(MaskName);

    private static Material material;

    internal static Material Material => material ??= new Material(ULS_ShaderDefOf.ULS_LiftSunShadowGpu.Shader)
    {
        color = MatBases.SunShadow.color
    };

    private static Material neighborMaterial;

    internal static Material NeighborMaterial
    {
        get
        {
            if (neighborMaterial == null)
            {
                neighborMaterial = new Material(ULS_ShaderDefOf.ULS_LiftNeighborShadowGpu.Shader)
                {
                    color = MatBases.SunShadowFade.color
                };
                if (paramsBuffer != null)
                {
                    neighborMaterial.SetBuffer(ParamsId, paramsBuffer);
                }

                if (maskBuffer != null)
                {
                    neighborMaterial.SetBuffer(MaskId, maskBuffer);
                }
            }

            return neighborMaterial;
        }
    }

    private static bool? layoutValid;
    private static bool? neighborLayoutValid;

    private static int slotTop;
    private static int slotGeneration;
    private static int allocatedBlocks;
    private static readonly List<(int start, int capacity)> freeBlocks = new List<(int start, int capacity)>();
    private static readonly List<(int start, int capacity)> pendingFree = new List<(int start, int capacity)>();

    private static Vector4[] paramsData = new Vector4[256];
    private static bool paramsDirty;
    private static ComputeBuffer paramsBuffer;

    private static float[] maskData = new float[4];
    private static ulong maskHash;
    private static ComputeBuffer maskBuffer;

    private static int nextMaskId;
    private static int nextCellsSerial;

    private static readonly List<ULS_LiftSunShadowCells> frameRuns = new List<ULS_LiftSunShadowCells>();
    private static int frame = -1;
    private static int frameSerial;
    private static int frameMaxSlot = -1;

    private static int buildMaxSlot = -1;

    private static bool DrawableOrReport()
    {
        if (layoutValid is { } known)
        {
            return known;
        }

        string missing = MissingBuffer(Material);
        if (missing != null)
        {
            ULS_LogText.ReportOnce("ULS_Log_Error_Visual_LiftSunShadow_LayoutMissingBuffer", 0, missing);
        }

        layoutValid = missing == null;
        return missing == null;
    }

    private static bool NeighborDrawableOrReport()
    {
        if (neighborLayoutValid is { } known)
        {
            return known;
        }

        string missing = MissingBuffer(NeighborMaterial);
        if (missing != null)
        {
            ULS_LogText.ReportOnce("ULS_Log_Error_Visual_LiftNeighborShadow_LayoutMissingBuffer", 0, missing);
        }

        neighborLayoutValid = missing == null;
        return missing == null;
    }

    private static string MissingBuffer(Material target)
    {
        var slots = target.engineMaterial.Shader.MaterialLayout.StorageBufferSlots;
        foreach (string name in new[] { ParamsName, MaskName })
        {
            bool found = false;
            foreach (var slot in slots)
            {
                if (slot.PropertyName == name)
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return name;
            }
        }

        return null;
    }

    private static void BeginFrame()
    {
        int now = RealTime.frameCount;
        if (frame == now)
        {
            return;
        }

        frame = now;
        frameSerial++;
        frameRuns.Clear();
        frameMaxSlot = -1;
        freeBlocks.AddRange(pendingFree);
        pendingFree.Clear();
    }

    private static int BlockCapacity(int needed)
    {
        int capacity = 4;
        while (capacity < needed)
        {
            capacity <<= 1;
        }

        return capacity;
    }

    private static int AllocateBlock(int capacity)
    {
        allocatedBlocks++;
        for (int i = 0; i < freeBlocks.Count; i++)
        {
            if (freeBlocks[i].capacity == capacity)
            {
                int reused = freeBlocks[i].start;
                freeBlocks.RemoveAt(i);
                return reused;
            }
        }

        int start = slotTop;
        slotTop += capacity;
        if (paramsData.Length < 1 + slotTop)
        {
            Array.Resize(ref paramsData, Math.Max(1 + slotTop, paramsData.Length * 2));
        }

        return start;
    }

    private static void EnsureBlock(ULS_ControllerGroupMapComponent groupComp, ULS_GroupLiftRun run,
        ULS_LiftSunShadowState state)
    {
        ULS_LiftSunShadowCells cells = state.cells;
        if (cells.maskId == 0)
        {
            cells.maskId = ++nextMaskId;
        }

        bool stale = state.slotStart < 0 || state.slotGeneration != slotGeneration;
        if (!stale && state.indexVersion == run.sunShadowVersion)
        {
            return;
        }

        IReadOnlyList<ULS_LiftFootprintEntry> footprints = groupComp.RenderView.GetInFlightFootprintViewFor(run);
        if (stale)
        {
            state.structureIndex.Clear();
        }

        int missing = 0;
        for (int i = 0; i < footprints.Count; i++)
        {
            if (!state.structureIndex.ContainsKey(footprints[i].structure))
            {
                missing++;
            }
        }

        int needed = 1 + state.structureIndex.Count + missing;
        if (stale || needed > state.slotCapacity)
        {
            bool grew = !stale;
            if (grew)
            {
                pendingFree.Add((state.slotStart, state.slotCapacity));
                allocatedBlocks--;
                state.structureIndex.Clear();
                needed = 1 + footprints.Count;
            }

            state.slotCapacity = BlockCapacity(needed);
            state.slotStart = AllocateBlock(state.slotCapacity);
            state.slotGeneration = slotGeneration;
            state.paramsTick = int.MinValue;
            if (grew)
            {
                groupComp.RenderView.NotifyLiftSunShadowChanged(run);
            }
        }

        for (int i = 0; i < footprints.Count; i++)
        {
            Building structure = footprints[i].structure;
            if (!state.structureIndex.ContainsKey(structure))
            {
                state.structureIndex[structure] = 1 + state.structureIndex.Count;
            }
        }

        state.indexVersion = run.sunShadowVersion;
    }

    private static int SlotOf(ULS_ControllerGroupMapComponent groupComp, ULS_GroupLiftRun run, Building structure)
    {
        ULS_LiftSunShadowState state = run.sunShadowState;
        EnsureBlock(groupComp, run, state);
        if (!state.structureIndex.TryGetValue(structure, out int index))
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText(
                "ULS_Log_Throw_Visual_LiftSunShadow_StructureWithoutSlot", structure, run.groupId));
        }

        int slot = state.slotStart + index;
        buildMaxSlot = Math.Max(buildMaxSlot, slot);
        return slot;
    }

    private static void WriteParams(ULS_ControllerGroupMapComponent groupComp, ULS_GroupLiftRun run)
    {
        ULS_LiftSunShadowState state = run.sunShadowState;
        EnsureBlock(groupComp, run, state);
        int tick = Find.TickManager.TicksGame;
        int sinkRevision = groupComp.LiftDriver.SinkCurveRevision;
        if (state.paramsTick == tick && state.paramsVersion == run.sunShadowVersion &&
            state.paramsEpoch == groupComp.RenderView.LiftSunShadowEpoch && state.paramsSinkRevision == sinkRevision)
        {
            return;
        }

        float maskId = state.cells.maskId;
        IReadOnlyList<ULS_LiftFootprintEntry> footprints = groupComp.RenderView.GetInFlightFootprintViewFor(run);
        for (int i = 0; i < footprints.Count; i++)
        {
            ULS_LiftFootprintEntry entry = footprints[i];
            SetParam(state.slotStart + state.structureIndex[entry.structure],
                new Vector4(entry.drop, entry.sunShadowHeight, maskId, 0f));
        }

        float shaftDrop = groupComp.RenderView.TryGetInFlightShaftFor(run, out ULS_LiftShaftEntry shaft) ? shaft.drop : 0f;
        Vector4 well = paramsData[1 + state.slotStart];
        SetParam(state.slotStart, new Vector4(shaftDrop, well.y, maskId, well.w));
        if (state.neighborCoveredDrop >= 0f && shaftDrop > state.neighborCoveredDrop)
        {
            groupComp.RenderView.NotifyLiftSunShadowNeighborCandidatesStale(run);
        }

        state.paramsTick = tick;
        state.paramsVersion = run.sunShadowVersion;
        state.paramsEpoch = groupComp.RenderView.LiftSunShadowEpoch;
        state.paramsSinkRevision = sinkRevision;
    }

    private static void SetParam(int slot, Vector4 value)
    {
        if (paramsData[1 + slot] != value)
        {
            paramsData[1 + slot] = value;
            paramsDirty = true;
        }
    }

    internal static int PrepareNeighborPiece(ULS_ControllerGroupMapComponent groupComp, ULS_GroupLiftRun run,
        float wellDepth, float strength01, out int generation)
    {
        generation = slotGeneration;
        if (!NeighborDrawableOrReport())
        {
            return -1;
        }

        ULS_LiftSunShadowState state = run.sunShadowState;
        WriteParams(groupComp, run);
        Vector4 well = paramsData[1 + state.slotStart];
        SetParam(state.slotStart, new Vector4(well.x, wellDepth, well.z, strength01));
        if (state.cells.filledVersion != run.sunShadowVersion)
        {
            FillCells(run);
        }

        MarkFrameRun(state.cells, state.slotStart);
        generation = state.slotGeneration;
        return state.slotStart;
    }

    private static void MarkFrameRun(ULS_LiftSunShadowCells cells, int fragmentMaxSlot)
    {
        BeginFrame();
        frameMaxSlot = Math.Max(frameMaxSlot, fragmentMaxSlot);
        if (cells.markedFrame == frameSerial || cells.memberCells.Count == 0)
        {
            return;
        }

        cells.markedFrame = frameSerial;
        frameRuns.Add(cells);
    }

    internal static void UploadFrame()
    {
        BeginFrame();
        if (frameRuns.Count == 0)
        {
            return;
        }

        if (frameMaxSlot >= slotTop)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText(
                "ULS_Log_Throw_Visual_LiftSunShadow_SlotOutOfRange", frameMaxSlot, slotTop));
        }

        Vector3 cast = ULS_LiftClipRenderer.QuantizedShadowCast();
        Vector4 head = new Vector4(cast.x, cast.z, ULS_LiftClipRenderer.DepthPerSinkCell, 0f);
        if (paramsData[0] != head)
        {
            paramsData[0] = head;
            paramsDirty = true;
        }

        Material target = Material;
        if (paramsBuffer == null || paramsBuffer.count < 1 + slotTop)
        {
            paramsBuffer?.Release();
            paramsBuffer = new ComputeBuffer(paramsData.Length, 16);
            paramsBuffer.SetData(paramsData);
            target.SetBuffer(ParamsId, paramsBuffer);
            neighborMaterial?.SetBuffer(ParamsId, paramsBuffer);
            paramsDirty = false;
        }
        else if (paramsDirty)
        {
            paramsBuffer.SetData(paramsData, 0, 0, 1 + slotTop);
            paramsDirty = false;
        }

        ulong hash = MaskHash(frameRuns);
        if (hash == maskHash && maskBuffer != null)
        {
            return;
        }

        maskHash = hash;
        BuildMask(frameRuns, ref maskData);
        if (maskBuffer == null || maskBuffer.count != maskData.Length)
        {
            maskBuffer?.Release();
            maskBuffer = new ComputeBuffer(maskData.Length, 4);
            target.SetBuffer(MaskId, maskBuffer);
            neighborMaterial?.SetBuffer(MaskId, maskBuffer);
        }

        maskBuffer.SetData(maskData);
    }

    private static ulong MaskHash(List<ULS_LiftSunShadowCells> runs)
    {
        ulong hash = 14695981039346656037UL;
        for (int i = 0; i < runs.Count; i++)
        {
            hash = (hash ^ (ulong)runs[i].maskId) * 1099511628211UL;
            hash = (hash ^ (ulong)runs[i].serial) * 1099511628211UL;
        }

        return hash;
    }

    private static void BuildMask(List<ULS_LiftSunShadowCells> runs, ref float[] data)
    {
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        for (int i = 0; i < runs.Count; i++)
        {
            foreach (IntVec3 cell in runs[i].memberCells)
            {
                minX = Math.Min(minX, cell.x);
                minZ = Math.Min(minZ, cell.z);
                maxX = Math.Max(maxX, cell.x);
                maxZ = Math.Max(maxZ, cell.z);
            }
        }

        int width = minX <= maxX ? maxX - minX + 1 : 0;
        int height = minZ <= maxZ ? maxZ - minZ + 1 : 0;
        int length = 4 + Math.Max(1, width * height);
        if (data.Length != length)
        {
            data = new float[length];
        }
        else
        {
            Array.Clear(data);
        }

        data[0] = minX;
        data[1] = minZ;
        data[2] = width;
        data[3] = height;
        for (int i = 0; i < runs.Count; i++)
        {
            foreach (IntVec3 cell in runs[i].memberCells)
            {
                data[4 + (cell.z - minZ) * width + (cell.x - minX)] = runs[i].maskId;
            }
        }
    }

    internal static void ReleaseRun(ULS_GroupLiftRun run)
    {
        ULS_LiftSunShadowState state = run.sunShadowState;
        if (state.slotStart >= 0 && state.slotGeneration == slotGeneration)
        {
            pendingFree.Add((state.slotStart, state.slotCapacity));
            allocatedBlocks--;
        }

        state.slotStart = -1;
        state.neighborCoveredDrop = -1f;
        frameRuns.Remove(state.cells);
        fragments.RemoveWhere(key => key.run == run);
        baseFragments.RemoveWhere(key => key.run == run);
    }

    internal static void ForgetMap(ULS_MapForget forget)
    {
        foreach (ULS_GroupLiftRun run in forget.RunsOfMap)
        {
            ReleaseRun(run);
        }

        fragments.RemoveWhere(key => forget.OwnsRun(key.run));
        baseFragments.RemoveWhere(key => forget.OwnsRun(key.run));
    }
}
