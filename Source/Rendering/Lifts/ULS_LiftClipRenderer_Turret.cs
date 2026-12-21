namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    internal const string TurretTopMeshName = "uls_lift_turret_top";

    internal static void CollectTurretTopParts(Building loweredBuilding, List<ULS_LiftPart> parts, float southLineRel)
    {
        if (loweredBuilding is not Building_TurretGun turret)
        {
            return;
        }

        TurretTop top = turret.Top;
        Material material = turret.TurretTopMaterial;
        if (top == null || material == null)
        {
            return;
        }

        TurretRecoil(turret, top, out Vector3 recoilDrawOffset, out float recoilAngleOffset);

        Vector3 topOffset = new Vector3(turret.def.building.turretTopOffset.x, 0f,
            turret.def.building.turretTopOffset.y);
        topOffset = topOffset.RotatedBy(recoilAngleOffset) + recoilDrawOffset;
        float aimAngle = turret.CurrentEffectiveVerb?.AimAngleOverride ?? top.CurRotation;
        float topDrawSize = turret.def.building.turretTopDrawSize;

        Vector3 offset = topOffset + Altitudes.AltIncVect;
        Quaternion rotation = (TurretTop.ArtworkRotation + aimAngle).ToQuat();
        parts.Add(new ULS_LiftPart(MeshPool.plane10,
            Matrix4x4.TRS(offset, rotation, new Vector3(topDrawSize, 1f, topDrawSize)), material, 0,
            southLineRel, TurretTopMeshName));
    }

    internal static void TurretRecoil(Building_TurretGun turret, TurretTop top, out Vector3 drawOffset,
        out float angleOffset)
    {
        drawOffset = Vector3.zero;
        angleOffset = 0f;
        if (turret.def.building.IsMortar)
        {
            EquipmentUtility.Recoil(turret.def.building.turretGunDef,
                turret.AttackVerb as Verb_LaunchProjectile, out drawOffset, out angleOffset, top.CurRotation);
        }
    }

    internal static void DrawTurretTopFlat(Building structure, IntVec3 cell, Rot4 rot, Vector3 offset)
    {
        List<ULS_LiftPart> parts = turretTopScratch;
        parts.Clear();
        CollectTurretTopParts(structure, parts, southLineRel: float.NegativeInfinity);
        Vector3 center = GenThing.TrueCenter(cell, rot, structure.def.Size, structure.def.Altitude) + offset;
        Matrix4x4 world = Matrix4x4.Translate(center);
        foreach (ULS_LiftPart part in parts)
        {
            ULS_MeshDraw.Draw(part.mesh, world * part.localToCenter, part.material, ULS_ClipBuffer.None);
        }

        parts.Clear();
    }

    [ULS_ScratchBuffer]
    private static readonly List<ULS_LiftPart> turretTopScratch = new();

    internal static bool PartsVaryPerFrame(Building structure)
    {
        return structure is Frame || structure is Building_TurretGun;
    }

    private static readonly float RecoilReachPerPower = MathF.Sqrt(0.02f * 0.02f + 0.05f * 0.05f);

    private static bool TryGetTurretTopEnvelopeNorth(Building loweredBuilding, out float north)
    {
        north = 0f;
        if (loweredBuilding is not Building_TurretGun turret || !TurretTopReach(turret, out float reach))
        {
            return false;
        }

        BuildingProperties building = turret.def.building;
        float centerNorth = building.turretTopOffset.y;
        if (building.IsMortar && building.turretGunDef is { recoilPower: > 0f } gun)
        {
            centerNorth = building.turretTopOffset.magnitude + gun.recoilPower * RecoilReachPerPower;
        }

        north = centerNorth + reach;
        return true;
    }

    private static bool TryGetTurretTopEnvelopeSouth(Building structure, out float south)
    {
        south = 0f;
        if (structure is not Building_TurretGun turret || !TurretTopReach(turret, out float reach))
        {
            return false;
        }

        BuildingProperties building = turret.def.building;
        float centerSouth = building.turretTopOffset.y;
        if (building.IsMortar && building.turretGunDef is { recoilPower: > 0f } gun)
        {
            centerSouth = -(building.turretTopOffset.magnitude + gun.recoilPower * RecoilReachPerPower);
        }

        south = centerSouth - reach;
        return true;
    }

    private static bool TurretTopReach(Building_TurretGun turret, out float reach)
    {
        reach = 0f;
        if (turret.Top == null || turret.TurretTopMaterial is not { } material ||
            ULS_LiftMeshKernel.IsFullyTransparent(material))
        {
            return false;
        }

        float size = turret.def.building.turretTopDrawSize;
        ULS_LiftPart unrotated = new ULS_LiftPart(MeshPool.plane10,
            Matrix4x4.Scale(new Vector3(size, 1f, size)), material, 0, 0f, TurretTopMeshName);
        ULS_LiftMeshKernel.MeasureOpaqueRect(unrotated, out Rect rect);
        reach = MathF.Sqrt(Math.Max(rect.xMin * rect.xMin, rect.xMax * rect.xMax) +
                           Math.Max(rect.yMin * rect.yMin, rect.yMax * rect.yMax));
        return true;
    }
}
