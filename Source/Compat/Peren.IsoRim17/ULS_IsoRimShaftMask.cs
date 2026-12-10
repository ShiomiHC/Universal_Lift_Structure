using System.Collections.Generic;
using HarmonyLib;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[StaticConstructorOnStartup]
internal sealed class ULS_IsoRimShaftMask
{
    private static readonly int TexId = Shader.PropertyToID("_ULSHoleTex");
    private static readonly int HoleId = Shader.PropertyToID("_ULSHole");
    private static readonly int DepthsId = Shader.PropertyToID("_ULSHoleDepths");
    private static readonly int World0Id = Shader.PropertyToID("_ULSWorld0");
    private static readonly int WorldXId = Shader.PropertyToID("_ULSWorldX");
    private static readonly int WorldZId = Shader.PropertyToID("_ULSWorldZ");

    private static Texture2D placeholder;

    private static bool depthsPublished;

    private readonly Dictionary<IntVec3, int> uploaded = new();
    private readonly Dictionary<ULS_GroupLiftRun, int> slots = new();
    private readonly List<ULS_GroupLiftRun> releasedScratch = new();
    private readonly HashSet<ULS_GroupLiftRun> liveScratch = new();
    private readonly Dictionary<ULS_GroupLiftRun, float> depthScratch = new();
    private readonly Stack<int> freeSlots = new();
    private int nextSlot;
    private Vector4[] depths = new Vector4[16];
    private Texture2D texture;
    private Color32[] pixels;
    private Map textureMap;
    private int publishedFrame = -1;

    internal bool CachesEmpty => texture == null && uploaded.Count == 0 && textureMap == null && slots.Count == 0;

    internal void ClearCaches()
    {
        if (texture != null)
        {
            placeholder ??= new Texture2D(1, 1, TextureFormat.RGBA32, mipChain: false, linear: true)
            {
                name = "ULS_IsoRimShaftMaskEmpty"
            };
            Shader.SetGlobalTexture(TexId, placeholder);
            Shader.SetGlobalVector(HoleId, Vector4.zero);
            Object.Destroy(texture);
        }

        texture = null;
        pixels = null;
        textureMap = null;
        uploaded.Clear();
        ReleaseAllSlots();
        publishedFrame = -1;
    }

    internal void ForgetMap(ULS_MapForget forget)
    {
        if (ReferenceEquals(textureMap, forget.map))
        {
            ClearCaches();
            return;
        }

        foreach (ULS_GroupLiftRun run in slots.Keys)
        {
            if (forget.OwnsRun(run))
            {
                releasedScratch.Add(run);
            }
        }

        foreach (ULS_GroupLiftRun run in releasedScratch)
        {
            freeSlots.Push(slots[run]);
            slots.Remove(run);
        }

        releasedScratch.Clear();
    }

    internal void Publish(Camera cam)
    {
        if (!depthsPublished)
        {
            Shader.SetGlobalVectorArray(DepthsId, depths);
            depthsPublished = true;
        }

        if (publishedFrame == Time.frameCount)
        {
            return;
        }

        publishedFrame = Time.frameCount;
        Map map = Find.CurrentMap;
        ULS_IsoRimLiftIndex index = ULS_IsoRimLiftPresenter.Instance.Index;
        IReadOnlyDictionary<IntVec3, float> holes = map == null ? null : index.HoleDepthsOf(map);
        if (cam == null || holes == null || holes.Count == 0)
        {
            ReleaseAllSlots();
            Shader.SetGlobalVector(HoleId, Vector4.zero);
            return;
        }

        IReadOnlyDictionary<IntVec3, ULS_GroupLiftRun> runs = index.HoleRunsOf(map);
        AssignSlots(holes, runs);
        Upload(map, runs);
        PublishDepths();
        if (uploaded.Count == 0)
        {
            Shader.SetGlobalVector(HoleId, Vector4.zero);
            return;
        }

        Matrix4x4 worldToCamera = cam.worldToCameraMatrix;
        Vector3 origin = worldToCamera.MultiplyPoint(Vector3.zero);
        Shader.SetGlobalTexture(TexId, texture);
        Shader.SetGlobalVector(World0Id, origin);
        Shader.SetGlobalVector(WorldXId, worldToCamera.MultiplyVector(Vector3.right).normalized);
        Shader.SetGlobalVector(WorldZId, worldToCamera.MultiplyVector(Vector3.forward).normalized);
        Shader.SetGlobalVector(HoleId, new Vector4(map.Size.x, map.Size.z, 1f, 0f));
    }

    private void AssignSlots(IReadOnlyDictionary<IntVec3, float> holes, IReadOnlyDictionary<IntVec3, ULS_GroupLiftRun> runs)
    {
        liveScratch.Clear();
        depthScratch.Clear();
        foreach ((IntVec3 cell, ULS_GroupLiftRun run) in runs)
        {
            liveScratch.Add(run);
            depthScratch[run] = holes[cell];
        }

        foreach (ULS_GroupLiftRun run in slots.Keys)
        {
            if (!liveScratch.Contains(run))
            {
                releasedScratch.Add(run);
            }
        }

        foreach (ULS_GroupLiftRun run in releasedScratch)
        {
            freeSlots.Push(slots[run]);
            slots.Remove(run);
        }

        releasedScratch.Clear();
        foreach (ULS_GroupLiftRun run in liveScratch)
        {
            if (slots.ContainsKey(run))
            {
                continue;
            }

            slots[run] = freeSlots.Count > 0 ? freeSlots.Pop() : nextSlot++;
        }
    }

    private void ReleaseAllSlots()
    {
        slots.Clear();
        freeSlots.Clear();
        nextSlot = 0;
    }

    private void PublishDepths()
    {
        int vectors = (nextSlot + 3) / 4;
        if (vectors > depths.Length)
        {
            System.Array.Resize(ref depths, System.Math.Max(vectors, depths.Length * 2));
        }

        foreach ((ULS_GroupLiftRun run, int slot) in slots)
        {
            depths[slot >> 2][slot & 3] = depthScratch[run];
        }

        Shader.SetGlobalVectorArray(DepthsId, depths);
    }

    private void Upload(Map map, IReadOnlyDictionary<IntVec3, ULS_GroupLiftRun> runs)
    {
        if (textureMap != map || texture == null)
        {
            if (texture != null)
            {
                Object.Destroy(texture);
            }

            texture = new Texture2D(map.Size.x, map.Size.z, TextureFormat.RGBA32, mipChain: false, linear: true)
            {
                name = "ULS_IsoRimShaftMask",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            pixels = new Color32[map.Size.x * map.Size.z];
            textureMap = map;
            uploaded.Clear();
        }
        else if (Unchanged(map, runs))
        {
            return;
        }

        foreach (IntVec3 cell in uploaded.Keys)
        {
            pixels[cell.z * map.Size.x + cell.x] = default;
        }

        uploaded.Clear();
        foreach ((IntVec3 cell, ULS_GroupLiftRun run) in runs)
        {
            if (!Masked(map, cell) || !slots.TryGetValue(run, out int slot))
            {
                continue;
            }

            pixels[cell.z * map.Size.x + cell.x] = new Color32(255, (byte)(slot >> 16), (byte)(slot >> 8), (byte)slot);
            uploaded[cell] = slot;
        }

        texture.SetPixels32(pixels);
        texture.Apply(updateMipmaps: false);
    }

    private static bool Masked(Map map, IntVec3 cell)
    {
        return !ULS_IsoRimFloorBand.IsUpper(map, cell);
    }

    private bool Unchanged(Map map, IReadOnlyDictionary<IntVec3, ULS_GroupLiftRun> runs)
    {
        int count = 0;
        foreach ((IntVec3 cell, ULS_GroupLiftRun run) in runs)
        {
            if (!Masked(map, cell) || !slots.TryGetValue(run, out int slot))
            {
                continue;
            }

            count++;
            if (!uploaded.TryGetValue(cell, out int code) || code != slot)
            {
                return false;
            }
        }

        return count == uploaded.Count;
    }
}

[HarmonyPatch(typeof(TickManager), nameof(TickManager.TickManagerUpdate))]
internal static class Patch_IsoRimShaftMaskPublish
{
    private static void Postfix()
    {
        if (View3D.Active)
        {
            ULS_IsoRimLiftPresenter.Instance.ShaftMask.Publish(Find.Camera);
        }
    }
}
