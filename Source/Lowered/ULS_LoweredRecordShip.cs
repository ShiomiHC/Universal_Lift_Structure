namespace Universal_Lift_Structure;

internal static class ULS_LoweredRecordShip
{
    internal static int LandingDelta()
    {
        return Find.CurrentGravship?.Rotation.AsInt ?? 0;
    }

    internal static void RotateRecord(ULS_LoweredRecord record, int deltaInt)
    {
        if (deltaInt == 0 || record?.thing?.def is not { } def)
        {
            return;
        }

        record.rotation = RotatedForShip(def, record.rotation, deltaInt);
        RotateLinkMasks(record.stowedLinkMaskOffsets, record.stowedLinkMaskValues, deltaInt);
        RotateDrawPose(record, deltaInt);
    }

    internal static void RotateLinkMasks(List<IntVec3> offsets, List<byte> values, int deltaInt)
    {
        if (deltaInt == 0 || offsets is not { Count: > 0 })
        {
            return;
        }

        Rot4 deltaRot = new Rot4(deltaInt);
        for (int i = 0; i < offsets.Count; i++)
        {
            offsets[i] = offsets[i].RotatedBy(deltaRot);
            if (values != null && i < values.Count)
            {
                int mask = values[i];
                values[i] = (byte)(RotateLinkNibble(mask & 0xF, deltaInt) | (RotateLinkNibble(mask >> 4, deltaInt) << 4));
            }
        }
    }

    internal static IntVec3 LandedOffset(ThingDef def, IntVec3 offset, Rot4 shipRotation)
    {
        IntVec3 local = PrefabUtility.GetAdjustedLocalPosition(offset, shipRotation);
        if (!def.rotatable && def.size.x == def.size.z)
        {
            IntVec2 size = def.size;
            GenAdj.AdjustForRotation(ref local, ref size, def.defaultPlacingRot, shipRotation);
        }

        return local;
    }

    internal static Rot4 RotatedForShip(ThingDef def, Rot4 rotation, int deltaInt)
    {
        return !def.rotatable && (def.size.x == def.size.z || def.category != ThingCategory.Building)
            ? def.defaultPlacingRot
            : new Rot4((rotation.AsInt + deltaInt) % 4);
    }

    internal static void RotateDrawPose(ULS_LoweredRecord record, int deltaInt)
    {
        if (!record.drawPoseCaptured)
        {
            return;
        }

        Rot4 deltaRot = new Rot4(deltaInt);
        bool fixedRotation = record.thing is Pawn { kindDef.useFixedRotation: true };
        if (record.drawPosture == PawnPosture.Standing && !fixedRotation)
        {
            record.drawFacing = new Rot4((record.drawFacing.AsInt + deltaInt) % 4);
        }

        if (record.bed != null && record.thing is Pawn { RaceProps.Humanlike: true })
        {
            record.drawBodyAngle = (record.drawBodyAngle + deltaRot.AsAngle) % 360f;
        }

        if (!fixedRotation)
        {
            Vector3 offset = record.drawBodyOffset;
            Vector3 turned = new Vector3(offset.x, 0f, offset.z).RotatedBy(deltaRot);
            record.drawBodyOffset = new Vector3(turned.x, offset.y, turned.z);
        }

        Vector3 center = record.drawCenterOffset;
        Vector3 centerTurned = new Vector3(center.x, 0f, center.z).RotatedBy(deltaRot);
        record.drawCenterOffset = new Vector3(centerTurned.x, center.y, centerTurned.z);
        record.drawLinkMask = RotateLinkNibble(record.drawLinkMask & 0xF, deltaInt);
    }

    internal static int RotateLinkNibble(int nibble, int deltaInt)
    {
        return ((nibble << deltaInt) | (nibble >> (4 - deltaInt))) & 0xF;
    }
}
