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
        AccessTools.FieldRefAccess<VehicleDrawTracker, List<IParallelRenderer>>("parallelRenderers");

    private delegate void DrawAtCall(VehiclePawn vehicle, in Vector3 drawLoc, Rot8 rot, float rotation);

    private delegate void TrackerPhaseCall(VehicleDrawTracker tracker, DrawPhase phase, in Vector3 drawLoc, Rot8 rot,
        float rotation);

    private static readonly DrawAtCall DrawAt = AccessTools.MethodDelegate<DrawAtCall>(
        AccessTools.Method(typeof(VehiclePawn), nameof(VehiclePawn.DrawAt),
            new[] { typeof(Vector3).MakeByRefType(), typeof(Rot8), typeof(float) })
        ?? throw new MissingMethodException(nameof(VehiclePawn), nameof(VehiclePawn.DrawAt)));

    private static readonly TrackerPhaseCall TrackerPhase = AccessTools.MethodDelegate<TrackerPhaseCall>(
        AccessTools.Method(typeof(VehicleDrawTracker), nameof(VehicleDrawTracker.DynamicDrawPhaseAt))
        ?? throw new MissingMethodException(nameof(VehicleDrawTracker), nameof(VehicleDrawTracker.DynamicDrawPhaseAt)));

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

    internal override float? SouthEdgeZ(Pawn pawn, float bodyZ)
    {
        return bodyZ - pawn.OccupiedRect().Height * 0.5f;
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
        if (!ULS_PlatformPawnDraw.TryGet(vehicle, out ULS_PlatformPawnDraw.Entry entry))
        {
            return;
        }

        Vector3 loc = new Vector3(footprint.minX + footprint.Width * 0.5f, vehicle.def.Altitude,
            footprint.minZ + footprint.Height * 0.5f - entry.sink) + entry.Offset;
        Rot8 rot = vehicle.VehicleDef.graphicData.drawRotated ? new Rot8(rotation, vehicle.Angle) : Rot8.North;
        float extraRotation = vehicle.Transform.rotation;
        EnsureRenderers(vehicle, loc, rot, extraRotation);
        DrawAt(vehicle, in loc, rot, extraRotation);
    }

    private static void EnsureRenderers(VehiclePawn vehicle, in Vector3 loc, Rot8 rot, float extraRotation)
    {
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
