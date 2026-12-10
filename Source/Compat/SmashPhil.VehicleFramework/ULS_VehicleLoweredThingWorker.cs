using System;
using System.Collections.Generic;
using HarmonyLib;
using SmashTools;
using SmashTools.Rendering;
using UnityEngine;
using Vehicles;
using Vehicles.Rendering;
using Verse;

namespace Universal_Lift_Structure.Compat.WithVehicleFramework;

internal sealed class ULS_VehicleLoweredThingWorker : ULS_LoweredThingWorker
{
    private static readonly AccessTools.FieldRef<VehicleDrawTracker, List<IParallelRenderer>> ParallelRenderers =
        ULS_VisualBinding.FieldRef<VehicleDrawTracker, List<IParallelRenderer>>("parallelRenderers",
            () => ULS_LogText.Report("ULS_Log_Warning_Visual_Vehicle_RendererRegistryMissing",
                ULS_VehicleLocate.Member("VehicleDrawTracker.parallelRenderers")));

    private delegate void DrawAtCall(VehiclePawn vehicle, in Vector3 drawLoc, Rot8 rot, float rotation);

    private delegate void TrackerPhaseCall(VehicleDrawTracker tracker, DrawPhase phase, in Vector3 drawLoc, Rot8 rot,
        float rotation);

    private static readonly DrawAtCall DrawAt = ULS_VisualBinding.Delegate<DrawAtCall>(
        AccessTools.Method(typeof(VehiclePawn), nameof(VehiclePawn.DrawAt),
            new[] { typeof(Vector3).MakeByRefType(), typeof(Rot8), typeof(float) }),
        () => ULS_LogText.Report("ULS_Log_Warning_Visual_Vehicle_LoweredDrawMissing", ULS_VehicleLocate.Member("VehiclePawn.DrawAt")));

    private static readonly TrackerPhaseCall TrackerPhase = ULS_VisualBinding.Delegate<TrackerPhaseCall>(
        AccessTools.Method(typeof(VehicleDrawTracker), nameof(VehicleDrawTracker.DynamicDrawPhaseAt)),
        () => ULS_LogText.Report("ULS_Log_Warning_Visual_Vehicle_RendererRegistryMissing",
            ULS_VehicleLocate.Member("VehicleDrawTracker.DynamicDrawPhaseAt")));

    internal override bool SelfDrawn => true;

    internal override CellRect Footprint(Thing thing, IntVec3 anchor, Rot4 rotation) =>
        thing is VehiclePawn vehicle ? vehicle.VehicleRect(anchor, rotation) : base.Footprint(thing, anchor, rotation);

    internal override IntVec3 SpawnCell(Thing thing, IntVec3 anchor, Rot4 rotation)
    {
        if (thing is not VehiclePawn vehicle)
        {
            return anchor;
        }

        CellRect occupied = vehicle.VehicleRect(anchor, rotation);
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                IntVec3 cell = anchor + new IntVec3(dx, 0, dz);
                if (GenAdj.OccupiedRect(cell, rotation, thing.def.size) == occupied)
                {
                    return cell;
                }
            }
        }

        ULS_LogText.Report("ULS_Log_Error_Gameplay_Vehicle_NoSpawnCell", thing, occupied);
        return anchor;
    }

    internal override float? SouthEdgeZ(Pawn pawn, float bodyZ, CellRect footprint)
    {
        return bodyZ - footprint.Height * 0.5f;
    }

    internal override float OpaqueTopZ(Pawn pawn, Rot4 rot, ULS_LoweredRecord record)
    {
        Graphic_Vehicle graphic = ((VehiclePawn)pawn).VehicleGraphic;
        bool swapped = rot.IsHorizontal && !graphic.ShouldDrawRotated;
        bool flipped = rot == Rot4.West && graphic.WestFlipped || rot == Rot4.East && graphic.EastFlipped;
        bool rotated = graphic.EastRotated && rot == Rot4.East || graphic.SouthRotated && rot == Rot4.South;
        if (flipped ? graphic.EastRotated : rotated)
        {
            swapped = !swapped;
        }

        float meshHeight = swapped ? graphic.drawSize.x : graphic.drawSize.y;
        if (graphic.MatAt(rot)?.mainTexture is Texture2D texture &&
            ULS_TextureOpaqueBounds.TryGetVerticalBounds(texture, out _, out float maxV))
        {
            return (maxV - 0.5f) * meshHeight;
        }

        return meshHeight * 0.5f;
    }

    internal override void DrawLowered(Pawn pawn, CellRect footprint, Rot4 rotation)
    {
        VehiclePawn vehicle = (VehiclePawn)pawn;
        if (DrawAt == null || !ULS_PlatformPawnDraw.TryGet(vehicle, out ULS_PlatformPawnDraw.Entry entry))
        {
            return;
        }

        DrawVehicle(vehicle, footprint, rotation, new Vector3(0f, 0f, -entry.sink) + entry.Offset);
    }

    internal override void CollectGhostParts(Thing thing, ULS_LoweredRecord record, IntVec3 cell,
        List<(Mesh mesh, Matrix4x4 matrix, Material material)> into)
    {
        if (DrawAt == null || thing is not VehiclePawn vehicle)
        {
            return;
        }

        using (new ULS_DrawCapture.Scope(into))
        {
            DrawVehicle(vehicle, Footprint(vehicle, cell, record.rotation), record.rotation, Vector3.zero);
        }

        into.Sort(static (a, b) => a.matrix.m13.CompareTo(b.matrix.m13));
    }

    private static void DrawVehicle(VehiclePawn vehicle, CellRect footprint, Rot4 rotation, Vector3 offset)
    {
        Vector3 loc = new Vector3(footprint.minX + footprint.Width * 0.5f, vehicle.def.Altitude,
            footprint.minZ + footprint.Height * 0.5f) + offset;
        Rot8 rot = vehicle.VehicleDef.graphicData.drawRotated ? new Rot8(rotation, vehicle.Angle) : Rot8.North;
        float extraRotation = vehicle.Transform.rotation;
        EnsureRenderers(vehicle, loc, rot, extraRotation);
        DrawAt(vehicle, in loc, rot, extraRotation);
    }

    private static void EnsureRenderers(VehiclePawn vehicle, in Vector3 loc, Rot8 rot, float extraRotation)
    {
        if (ParallelRenderers == null || TrackerPhase == null)
        {
            return;
        }

        List<IParallelRenderer> registered = ParallelRenderers(vehicle.DrawTracker);
        bool missing = false;
        foreach (VehicleRoleHandler handler in vehicle.handlers)
        {
            if (handler.role.PawnRenderer != null && !registered.Contains(handler))
            {
                missing = true;
                break;
            }
        }

        CompVehicleTurrets turrets = vehicle.CompVehicleTurrets;
        if (!missing && turrets != null)
        {
            foreach (VehicleTurret turret in turrets.Turrets)
            {
                if (!turret.NoGraphic && turret.attachedTo == null && !registered.Contains(turret))
                {
                    missing = true;
                    break;
                }
            }
        }

        if (!missing)
        {
            return;
        }

        vehicle.ResetRenderStatus();
        turrets?.RevalidateTurrets();
        TrackerPhase(vehicle.DrawTracker, DrawPhase.EnsureInitialized, in loc, rot, extraRotation);
    }
}
