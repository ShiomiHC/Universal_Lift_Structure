namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    private static readonly Vector3 MultiTileMoverDrawScale = new Vector3(0.5f, 1f, 1f);

    internal static float DoorPartAltitudeStep(Map map)
    {
        return LiftingRowAltitudeStep(map) * 0.2f;
    }

    internal enum DoorPart
    {
        Mover0,
        Mover1,
        UpperMover0,
        UpperMover1,
        Support,
        Top,
        Body,
        Jammed
    }

    internal static void CollectDoorParts(Building_Door door, Rot4 rot, float open01, List<ULS_LiftPart> parts)
    {
        parts.Clear();
        ThingDef def = door.def;
        Graphic graphic = door.Graphic;
        int sizeAlongZ = rot.IsHorizontal ? def.Size.x : def.Size.z;
        float south = -sizeAlongZ * 0.5f;

        if (door is Building_VacBarrier)
        {
            if (!door.Spawned || door.DoorPowerOn)
            {
                AddDoorPart(parts, DoorPart.Body, graphic.MeshAt(rot),
                    Matrix4x4.TRS(graphic.DrawOffset(rot), graphic.QuatFromRot(rot), Vector3.one),
                    graphic.MatAt(rot, door), 0, south);
            }
        }
        else if (door is Building_JammedDoor { Jammed: true })
        {
            Graphic jammed = door.GetComp<CompLabyrinthDoor>()?.Props.jammed?.Graphic;
            if (jammed != null)
            {
                AddDoorPart(parts, DoorPart.Jammed, jammed.MeshAt(rot),
                    Matrix4x4.TRS(jammed.DrawOffset(rot), jammed.QuatFromRot(rot), Vector3.one),
                    jammed.MatAt(rot, door), -2, south);
            }
        }
        else if (door is Building_MultiTileDoor)
        {
            if (!MultiTileDoorStuckOpen(door))
            {
                AddDoorMovers(parts, door, rot, DoorPart.Mover0, 0.25f + 0.35f * open01, graphic, -2,
                    MultiTileMoverDrawScale, south);

                Graphic upper = def.building.upperMoverGraphic?.Graphic;
                if (upper != null)
                {
                    AddDoorMovers(parts, door, rot, DoorPart.UpperMover0,
                        0.25f + 0.35f * Math.Clamp(open01 * 2.5f, 0f, 1f), upper, -1, MultiTileMoverDrawScale,
                        south);
                }
            }
        }
        else
        {
            AddDoorMovers(parts, door, rot, DoorPart.Mover0, 0.45f * open01, graphic, -2, Vector3.one, south);
        }

        if (door is Building_SupportedDoor)
        {
            AddDoorSupportAndTop(parts, door, rot, south);
        }
    }

    internal static bool MultiTileDoorStuckOpen(Building_Door door)
    {
        if (!door.Spawned || door.def.size == IntVec2.One)
        {
            return false;
        }

        foreach (IntVec3 cell in DoorUtility.WallRequirementCells(door.def, door.Position, door.Rotation))
        {
            if (!DoorUtility.EncapsulatingWallAt(cell, door.Map))
            {
                return true;
            }
        }

        return false;
    }

    internal static int DoorStateBits(Building structure)
    {
        return structure switch
        {
            Building_VacBarrier barrier => !barrier.Spawned || barrier.DoorPowerOn ? 1 : 0,
            Building_JammedDoor jammed => jammed.Jammed ? 2 : 0,
            Building_MultiTileDoor multi => MultiTileDoorStuckOpen(multi) ? 4 : 0,
            _ => 0
        };
    }

    private static void AddDoorPart(List<ULS_LiftPart> parts, DoorPart part, Mesh mesh, Matrix4x4 localToCenter,
        Material material, int altitudeLevel, float south)
    {
        if (mesh != null && material != null)
        {
            parts.Add(new ULS_LiftPart(mesh, localToCenter, material, altitudeLevel, south,
                "uls_lift_door_" + (int)part));
        }
    }

    private static void AddDoorMovers(List<ULS_LiftPart> parts, Building_Door door, Rot4 rot, DoorPart firstPart,
        float offsetDist, Graphic graphic, int altitudeLevel, Vector3 drawScaleFactor, float south)
    {
        ThingDef def = door.def;
        Rot4 axisRot = rot;
        axisRot.Rotate(RotationDirection.Clockwise);
        Vector3 scale = new Vector3(def.size.x * drawScaleFactor.x, drawScaleFactor.y, def.size.z * drawScaleFactor.z);
        Material material = graphic.MatAt(rot, door);

        for (int i = 0; i < 2; i++)
        {
            Vector3 axis = new Vector3(0f, 0f, i == 0 ? -def.size.x : def.size.x);
            Vector3 offset = axisRot.AsQuat * axis * offsetDist;
            AddDoorPart(parts, firstPart + i, i == 0 ? MeshPool.plane10 : MeshPool.plane10Flip,
                Matrix4x4.TRS(offset, rot.AsQuat, scale), material, altitudeLevel, south);
        }
    }

    private static void AddDoorSupportAndTop(List<ULS_LiftPart> parts, Building_Door door, Rot4 rot, float south)
    {
        BuildingProperties building = door.def.building;
        bool northSouth = rot == Rot4.North || rot == Rot4.South;
        Vector3 topOffset = northSouth ? building.doorTopHorizontalOffset : building.doorTopVerticalOffset;

        Graphic support = ColoredDoorGraphic(door, building.doorSupportGraphic);
        if (support != null)
        {
            AddDoorPart(parts, DoorPart.Support, support.MeshAt(rot),
                Matrix4x4.TRS(topOffset + building.doorSupportGraphicOffset + support.DrawOffset(rot),
                    support.QuatFromRot(rot), Vector3.one),
                support.MatAt(rot, door), northSouth ? 1 : 2, south);
        }

        Graphic top = ColoredDoorGraphic(door, building.doorTopGraphic);
        if (top != null)
        {
            AddDoorPart(parts, DoorPart.Top, top.MeshAt(rot),
                Matrix4x4.TRS(topOffset + building.doorTopGraphicOffset + top.DrawOffset(rot),
                    top.QuatFromRot(rot), Vector3.one),
                top.MatAt(rot, door), 2, south);
        }
    }

    private static Graphic ColoredDoorGraphic(Building_Door door, GraphicData data)
    {
        Graphic graphic = data?.Graphic;
        return graphic?.GetColoredVersion(graphic.Shader, door.DrawColor, door.Graphic.ColorTwo);
    }
}
