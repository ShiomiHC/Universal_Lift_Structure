using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimDoorOverhang
{
    private const float VanillaOpenDistance = 0.45f;

    private static readonly AccessTools.FieldRef<bool> Ghosting =
        ULS_VisualBinding.StaticFieldRef<bool>(typeof(DynamicModels), "Ghosting",
            () => ULS_LogText.Report("ULS_Log_Error_Gameplay_IsoRim_DoorOverhangMissing",
                ULS_IsoRimLocate.Member("DynamicModels.Ghosting")));

    private static readonly int BandId = Shader.PropertyToID("_Band");

    private enum DrawPath
    {
        None,
        Single,
        Wide,
        Supported
    }

    private static bool capturing;
    [ULS_ScratchBuffer]
    private static readonly List<(Model model, Vector3 position, float yaw, Matrix4x4 local)> captured = new();

    private static DrawPath PathOf(Building_Door door, out ModelEntry entry)
    {
        entry = null;
        IsoRimSettings settings = IsoRimMod.Settings;
        if (!settings.doors3D)
        {
            return DrawPath.None;
        }

        bool single = door.def.size.x == 1 && door.def.size.z == 1;
        if (door is Building_SupportedDoor && (single || door is not Building_MultiTileDoor) && settings.models3D &&
            ModelLibrary.TryGet(door.def, out entry) && entry.HasModel)
        {
            return DrawPath.Supported;
        }

        if (door is Building_MultiTileDoor && settings.models3D && ModelLibrary.TryGet(door.def, out entry) &&
            entry.doorLeaf != null && entry.HasModel)
        {
            return DrawPath.Wide;
        }

        entry = null;
        return single ? DrawPath.Single : DrawPath.None;
    }

    internal static Rect? Footprint(Building_Door door)
    {
        if (Ghosting == null)
        {
            return null;
        }

        DrawPath path = PathOf(door, out ModelEntry entry);
        if (path == DrawPath.None)
        {
            return null;
        }

        float open = ULS_LiftClipRenderer.StandingDoorOpen01(door);
        captured.Clear();
        capturing = true;
        bool ghostingWas = Ghosting();
        Rot4 rotationWas = door.Rotation;
        if (path == DrawPath.Supported && door.def.size == IntVec2.One)
        {
            door.Rotation = Building_LiftController.StandingRotation(door, door.Map);
        }

        Ghosting() = true;
        bool drawn;
        try
        {
            drawn = path switch
            {
                DrawPath.Supported => Doors.DrawSupported(door, entry, open),
                DrawPath.Wide => Doors.DrawWide(door, entry, open, ULS_LiftClipRenderer.MultiTileDoorStuckOpen(door)),
                _ => Doors.Draw(door, VanillaOpenDistance * open)
            };
        }
        finally
        {
            capturing = false;
            Ghosting() = ghostingWas;
            door.Rotation = rotationWas;
        }

        if (!drawn || captured.Count == 0)
        {
            captured.Clear();
            return null;
        }

        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach ((Model model, Vector3 position, float yaw, Matrix4x4 local) in captured)
        {
            Quaternion turn = Quaternion.AngleAxis(yaw, Vector3.up);
            for (int corner = 0; corner < 4; corner++)
            {
                var point = new Vector3((corner & 1) == 0 ? model.minX : model.maxX, 0f,
                    (corner & 2) == 0 ? model.minZ : model.maxZ);
                Vector3 world = position + turn * local.MultiplyPoint3x4(point);
                minX = MathF.Min(minX, world.x);
                maxX = MathF.Max(maxX, world.x);
                minZ = MathF.Min(minZ, world.z);
                maxZ = MathF.Max(maxZ, world.z);
            }
        }

        captured.Clear();
        Vector3 center = ULS_LiftOverhang.RectCenter(door.OccupiedRect());
        return new Rect(minX - center.x, minZ - center.z, maxX - minX, maxZ - minZ);
    }

    [HarmonyPatch(typeof(DynamicModels), nameof(DynamicModels.DrawLocal))]
    internal static class Patch_CaptureDrawLocal
    {
        private static bool Prefix(Model m, Vector3 position, float yaw, Matrix4x4 local)
        {
            if (!capturing)
            {
                return true;
            }

            if (m != null)
            {
                captured.Add((m, position, yaw, local));
            }

            return false;
        }
    }

    private static readonly AccessTools.FieldRef<Color> GhostColour = GhostColourOrNull();

    private static AccessTools.FieldRef<Color> GhostColourOrNull()
    {
        FieldInfo field = AccessTools.Field(typeof(DynamicModels), "GhostColour");
        return field != null && field.FieldType == typeof(Color) ? AccessTools.StaticFieldRefAccess<Color>(field) : null;
    }

    internal static bool CanGhost
    {
        get
        {
            if (Ghosting == null)
            {
                return false;
            }

            if (GhostColour != null)
            {
                return true;
            }

            ULS_LogText.ReportOnce("ULS_Log_Warning_Visual_IsoRim_GhostMemberMissing", 0x1507_6A02, ULS_IsoRimLocate.Member("DynamicModels.GhostColour"));
            return false;
        }
    }

    internal static bool DrawGhost(Building_Door door, Color colour)
    {
        DrawPath path = PathOf(door, out ModelEntry entry);
        if (path == DrawPath.None)
        {
            return false;
        }

        float open = ULS_LiftClipRenderer.StandingDoorOpen01(door);
        bool ghostingWas = Ghosting();
        Color colourWas = GhostColour();
        Ghosting() = true;
        GhostColour() = colour;
        try
        {
            return path switch
            {
                DrawPath.Supported => Doors.DrawSupported(door, entry, open),
                DrawPath.Wide => Doors.DrawWide(door, entry, open, ULS_LiftClipRenderer.MultiTileDoorStuckOpen(door)),
                _ => Doors.Draw(door, VanillaOpenDistance * open)
            };
        }
        finally
        {
            Ghosting() = ghostingWas;
            GhostColour() = colourWas;
        }
    }

    internal sealed class Request
    {
        internal int frame;
        internal readonly List<Rect> bands = new();
        internal readonly Dictionary<(Material source, int band), Material> materials = new();
    }

    private static Dictionary<Building_Door, Request> Requests => ULS_IsoRimLiftPresenter.Instance.doorFlashRequests;

    [ULS_ScratchBuffer]
    private static readonly List<Building_Door> pruneScratch = new();
    private static Request drawing;

    internal static bool IsEmpty => Requests.Count == 0;

    internal static bool RequestFlash(Building_Door door, Rect band)
    {
        if (PathOf(door, out _) == DrawPath.None)
        {
            return false;
        }

        int frame = RealTime.frameCount;
        if (!Requests.TryGetValue(door, out Request request))
        {
            Prune();
            request = new Request();
            Requests[door] = request;
        }

        if (request.frame != frame)
        {
            request.frame = frame;
            request.bands.Clear();
        }

        request.bands.Add(band);
        return true;
    }

    private static void BeginDoor(Building_Door door)
    {
        drawing = door != null && Requests.TryGetValue(door, out Request request) &&
                  request.frame >= RealTime.frameCount - 1 && !capturing
            ? request
            : null;
    }

    private static void EndDoor()
    {
        drawing = null;
    }

    [HarmonyPatch(typeof(Doors), nameof(Doors.Draw))]
    internal static class Patch_DoorDraw
    {
        private static void Prefix(Building_Door door) => BeginDoor(door);

        private static void Finalizer() => EndDoor();
    }

    [HarmonyPatch(typeof(Doors), nameof(Doors.DrawWide))]
    internal static class Patch_DoorDrawWide
    {
        private static void Prefix(Building_Door door) => BeginDoor(door);

        private static void Finalizer() => EndDoor();
    }

    [HarmonyPatch(typeof(Doors), nameof(Doors.DrawSupported))]
    internal static class Patch_DoorDrawSupported
    {
        private static void Prefix(Building_Door door) => BeginDoor(door);

        private static void Finalizer() => EndDoor();
    }

    [HarmonyPatch(typeof(DynamicModels), "Submit")]
    internal static class Patch_DoorSubmit
    {
        private static void Prefix(List<DynamicModels.Part> parts, Matrix4x4 matrix)
        {
            Request request = drawing;
            if (request == null || parts == null)
            {
                return;
            }

            Matrix4x4 projected = matrix;
            if (!ULS_MeshDraw.TryProject(ref projected))
            {
                return;
            }

            Vector2 shift = new Vector2(projected.m03 - matrix.m03, projected.m23 - matrix.m23);
            foreach (DynamicModels.Part part in parts)
            {
                if (part.outline || part.beam || part.mesh == null || part.material == null)
                {
                    continue;
                }

                for (int i = 0; i < request.bands.Count; i++)
                {
                    ULS_MeshDraw.Draw(part.mesh, matrix, FlashMaterial(request, part.material, i, shift), ULS_ClipBuffer.None);
                }
            }
        }
    }

    private static Material FlashMaterial(Request request, Material source, int bandIndex, Vector2 shift)
    {
        if (!request.materials.TryGetValue((source, bandIndex), out Material flash))
        {
            flash = ULS_OverlayDraw.NewOverhangFlashMaterial(source);
            request.materials[(source, bandIndex)] = flash;
        }

        ULS_OverlayDraw.SyncOverhangFlashTexture(flash, source);
        Rect band = request.bands[bandIndex];
        flash.SetVector(BandId, new Vector4(band.xMin + shift.x, band.yMin + shift.y, band.xMax + shift.x, band.yMax + shift.y));
        return flash;
    }

    private static void Prune()
    {
        foreach ((Building_Door door, Request request) in Requests)
        {
            if (!door.Spawned)
            {
                DestroyMaterials(request);
                pruneScratch.Add(door);
            }
        }

        foreach (Building_Door door in pruneScratch)
        {
            Requests.Remove(door);
        }

        pruneScratch.Clear();
    }

    private static void DestroyMaterials(Request request)
    {
        foreach (Material material in request.materials.Values)
        {
            UnityEngine.Object.Destroy(material);
        }

        request.materials.Clear();
    }

    internal static void Clear()
    {
        foreach (Request request in Requests.Values)
        {
            DestroyMaterials(request);
        }

        Requests.Clear();
        drawing = null;
    }

    internal static void ForgetMap(ULS_MapForget forget)
    {
        List<Building_Door> owned = new List<Building_Door>();
        foreach (Building_Door door in Requests.Keys)
        {
            if (forget.OwnsThing(door))
            {
                owned.Add(door);
            }
        }

        foreach (Building_Door door in owned)
        {
            Request request = Requests[door];
            if (ReferenceEquals(drawing, request))
            {
                drawing = null;
            }

            DestroyMaterials(request);
            Requests.Remove(door);
        }
    }
}
