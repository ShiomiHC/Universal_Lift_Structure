using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimFigureFreeze
{
    private readonly struct Direct
    {
        internal readonly Mesh mesh;
        internal readonly Matrix4x4 matrix;
        internal readonly Material material;
        internal readonly int layer;
        internal readonly int submeshIndex;
        internal readonly MaterialPropertyBlock properties;
        internal readonly int renderQueue;

        internal Direct(Mesh mesh, Matrix4x4 matrix, Material material, int layer, int submeshIndex,
            MaterialPropertyBlock properties, int renderQueue)
        {
            this.mesh = mesh;
            this.matrix = matrix;
            this.material = material;
            this.layer = layer;
            this.submeshIndex = submeshIndex;
            this.properties = properties;
            this.renderQueue = renderQueue;
        }
    }

    private sealed class Frame
    {
        internal Vector3 offset;
        internal int frameCount;
        internal bool sealedAtLowerIn;
        internal readonly List<(List<DynamicModels.Part> parts, Matrix4x4 matrix)> models = new();
        internal readonly List<Direct> directs = new();

        internal void Clear()
        {
            offset = Vector3.zero;
            frameCount = -1;
            sealedAtLowerIn = false;
            models.Clear();
            directs.Clear();
        }
    }

    private static readonly Action<List<DynamicModels.Part>, Matrix4x4> SubmitParts =
        ULS_VisualBinding.Delegate<Action<List<DynamicModels.Part>, Matrix4x4>>(
            AccessTools.Method(typeof(DynamicModels), "SubmitParts",
                new[] { typeof(List<DynamicModels.Part>), typeof(Matrix4x4) }),
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_FigureFreezeSubmitMissing",
                ULS_IsoRimLocate.Member("DynamicModels.SubmitParts")));

    private readonly Dictionary<Pawn, Frame> frames = new();

    private Frame recording;
    private Pawn recordingPawn;
    private Frame spare = new();
    private int submitDepth;

    [ULS_ScratchBuffer]
    private static readonly List<Pawn> pruneScratch = new();

    internal bool CachesEmpty
    {
        get
        {
            if (recording != null)
            {
                return false;
            }

            foreach (Frame frame in frames.Values)
            {
                if (!frame.sealedAtLowerIn)
                {
                    return false;
                }
            }

            return true;
        }
    }

    internal void ClearCaches()
    {
        foreach ((Pawn pawn, Frame frame) in frames)
        {
            if (!frame.sealedAtLowerIn)
            {
                pruneScratch.Add(pawn);
            }
        }

        for (int i = 0; i < pruneScratch.Count; i++)
        {
            frames.Remove(pruneScratch[i]);
        }

        pruneScratch.Clear();
        recording = null;
        recordingPawn = null;
        spare = new Frame();
        submitDepth = 0;
    }

    internal bool PersistentCachesEmpty => frames.Count == 0;

    internal void ClearPersistentCaches()
    {
        frames.Clear();
    }

    internal void ForgetMapCaches(ULS_MapForget forget)
    {
        foreach ((Pawn pawn, Frame frame) in frames)
        {
            if (!frame.sealedAtLowerIn && forget.OwnsThing(pawn))
            {
                pruneScratch.Add(pawn);
            }
        }

        for (int i = 0; i < pruneScratch.Count; i++)
        {
            frames.Remove(pruneScratch[i]);
        }

        pruneScratch.Clear();
        if (recordingPawn != null && forget.OwnsThing(recordingPawn))
        {
            recording = null;
            recordingPawn = null;
            spare = new Frame();
            submitDepth = 0;
        }
    }

    internal void ForgetMapPersistentCaches(ULS_MapForget forget)
    {
        foreach ((Pawn pawn, Frame frame) in frames)
        {
            if (frame.sealedAtLowerIn && forget.OwnsThing(pawn))
            {
                pruneScratch.Add(pawn);
            }
        }

        for (int i = 0; i < pruneScratch.Count; i++)
        {
            frames.Remove(pruneScratch[i]);
        }

        pruneScratch.Clear();
    }

    internal void Prune()
    {
        int now = RealTime.frameCount;
        foreach ((Pawn pawn, Frame frame) in frames)
        {
            bool stale = OnMap(pawn) ? frame.sealedAtLowerIn || frame.frameCount < now - 1 : !frame.sealedAtLowerIn;
            if (pawn.Destroyed || pawn.MapHeld == null || stale)
            {
                pruneScratch.Add(pawn);
            }
        }

        for (int i = 0; i < pruneScratch.Count; i++)
        {
            frames.Remove(pruneScratch[i]);
        }

        pruneScratch.Clear();
    }

    internal void Seal(Pawn pawn)
    {
        if (!frames.TryGetValue(pawn, out Frame frame))
        {
            return;
        }

        if (frame.frameCount >= RealTime.frameCount - 1)
        {
            frame.sealedAtLowerIn = true;
        }
        else
        {
            frames.Remove(pawn);
        }
    }

    internal bool TryReplay(Pawn pawn, Vector3 offset)
    {
        if (SubmitParts == null || !frames.TryGetValue(pawn, out Frame frame) || !frame.sealedAtLowerIn)
        {
            return false;
        }

        if (!Alive(frame))
        {
            frames.Remove(pawn);
            return false;
        }

        Matrix4x4 shift = Matrix4x4.Translate(offset - frame.offset);
        foreach ((List<DynamicModels.Part> parts, Matrix4x4 matrix) in frame.models)
        {
            SubmitParts(parts, shift * matrix);
        }

        foreach (Direct direct in frame.directs)
        {
            ULS_MeshDraw.DrawSubmitted(direct.mesh, shift * direct.matrix, direct.material, direct.layer,
                direct.submeshIndex, direct.properties, direct.renderQueue, ULS_ClipBuffer.None);
        }

        return true;
    }

    private static bool Alive(Frame frame)
    {
        foreach ((List<DynamicModels.Part> parts, Matrix4x4 _) in frame.models)
        {
            foreach (DynamicModels.Part part in parts)
            {
                if (!part.mesh || !part.material)
                {
                    return false;
                }
            }
        }

        foreach (Direct direct in frame.directs)
        {
            if (!direct.mesh || !direct.material)
            {
                return false;
            }
        }

        return true;
    }

    private static ULS_IsoRimFigureFreeze Active => ULS_IsoRimLiftPresenter.Instance.figureFreeze;

    private static bool OnMap(Pawn pawn)
    {
        return pawn.Spawned || pawn.Corpse is { Spawned: true };
    }

    private static bool InFlight(Pawn pawn, out ULS_PlatformPawnDraw.Entry entry)
    {
        return ULS_PlatformPawnDraw.TryGet(pawn, out entry) && entry.Displacement.y != 0f;
    }

    [HarmonyPatch(typeof(PawnRenderer), nameof(PawnRenderer.RenderPawnAt))]
    internal static class Patch_Scope
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(Pawn ___pawn, out bool __state)
        {
            __state = false;
            ULS_IsoRimFigureFreeze freeze = Active;
            if (ULS_DrawCapture.Active || freeze.recording != null || !OnMap(___pawn) || !InFlight(___pawn, out ULS_PlatformPawnDraw.Entry entry))
            {
                return;
            }

            Camera current = Camera.current;
            if (current != null && current != Find.Camera)
            {
                return;
            }

            __state = true;
            freeze.recording = freeze.spare;
            freeze.recording.Clear();
            freeze.recording.offset = entry.Displacement;
            freeze.recording.frameCount = RealTime.frameCount;
            freeze.recordingPawn = ___pawn;
        }

        private static void Finalizer(bool __state, Exception __exception)
        {
            if (!__state)
            {
                return;
            }

            ULS_IsoRimFigureFreeze freeze = Active;
            Frame done = freeze.recording;
            freeze.recording = null;
            if (__exception != null)
            {
                freeze.spare = done;
                return;
            }

            freeze.spare = freeze.frames.TryGetValue(freeze.recordingPawn, out Frame previous) ? previous : new Frame();
            freeze.frames[freeze.recordingPawn] = done;
            freeze.recordingPawn = null;
        }
    }

    [HarmonyPatch(typeof(DynamicModels), "Submit")]
    internal static class Patch_Models
    {
        private static void Prefix(List<DynamicModels.Part> parts, Matrix4x4 matrix)
        {
            ULS_IsoRimFigureFreeze freeze = Active;
            freeze.submitDepth++;
            if (freeze.recording != null && parts is { Count: > 0 })
            {
                Matrix4x4 recorded = DrawHook.floor ? DrawHook.floorMatrix * matrix : matrix;
                if (ULS_MeshDraw.AnchorAboveView)
                {
                    Matrix4x4 floor = ULS_IsoRimLoweredFigures.AboveViewFloor();
                    recorded = Matrix4x4.Translate(new Vector3(-floor.m03, -floor.m13, -floor.m23)) * recorded;
                }

                freeze.recording.models.Add((new List<DynamicModels.Part>(parts), recorded));
            }
        }

        private static void Finalizer()
        {
            Active.submitDepth--;
        }
    }

    [HarmonyPatch(typeof(Graphics), "DrawMeshCore")]
    internal static class Patch_Directs
    {
        [HarmonyAfter("isorim.floors")]
        private static void Prefix(Mesh mesh, Matrix4x4 matrix, Material material, int layer, int submeshIndex,
            MaterialPropertyBlock properties, int renderQueue)
        {
            ULS_IsoRimFigureFreeze freeze = Active;
            if (freeze.recording != null && freeze.submitDepth == 0 && mesh != null && material != null)
            {
                freeze.recording.directs.Add(new Direct(mesh, matrix, material, layer, submeshIndex, properties?.Clone(),
                    renderQueue));
            }
        }
    }
}
