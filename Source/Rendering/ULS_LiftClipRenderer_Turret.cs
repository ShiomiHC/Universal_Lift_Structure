namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    private static void CollectTurretTopParts(Building loweredBuilding, List<ULS_LiftPart> parts, float southLineRel)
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

        Vector3 recoilDrawOffset = Vector3.zero;
        float recoilAngleOffset = 0f;
        if (turret.def.building.IsMortar)
        {
            EquipmentUtility.Recoil(turret.def.building.turretGunDef,
                turret.AttackVerb as Verb_LaunchProjectile, out recoilDrawOffset, out recoilAngleOffset,
                top.CurRotation);
        }

        Vector3 topOffset = new Vector3(turret.def.building.turretTopOffset.x, 0f,
            turret.def.building.turretTopOffset.y);
        topOffset = topOffset.RotatedBy(recoilAngleOffset) + recoilDrawOffset;
        float aimAngle = turret.CurrentEffectiveVerb?.AimAngleOverride ?? top.CurRotation;
        float topDrawSize = turret.def.building.turretTopDrawSize;

        Vector3 offset = topOffset + Altitudes.AltIncVect;
        Quaternion rotation = (TurretTop.ArtworkRotation + aimAngle).ToQuat();
        parts.Add(new ULS_LiftPart(MeshPool.plane10,
            Matrix4x4.TRS(offset, rotation, new Vector3(topDrawSize, 1f, topDrawSize)), material, 0,
            southLineRel, "uls_lift_turret_top"));
    }

    private static readonly float RecoilReachPerPower = MathF.Sqrt(0.02f * 0.02f + 0.05f * 0.05f);

    private static bool TryGetTurretTopEnvelopeNorth(Building loweredBuilding, out float north)
    {
        north = 0f;
        if (loweredBuilding is not Building_TurretGun turret || turret.Top == null ||
            turret.TurretTopMaterial is not { } material)
        {
            return false;
        }

        BuildingProperties building = turret.def.building;
        float size = building.turretTopDrawSize;
        ULS_LiftPart unrotated = new ULS_LiftPart(MeshPool.plane10,
            Matrix4x4.Scale(new Vector3(size, 1f, size)), material, 0, 0f, "uls_lift_turret_top");
        ULS_LiftMeshKernel.MeasureOpaqueRect(unrotated, out Rect rect);
        float reach = MathF.Sqrt(Math.Max(rect.xMin * rect.xMin, rect.xMax * rect.xMax) +
                                 Math.Max(rect.yMin * rect.yMin, rect.yMax * rect.yMax));

        float centerNorth = building.turretTopOffset.y;
        if (building.IsMortar && building.turretGunDef is { recoilPower: > 0f } gun)
        {
            centerNorth = building.turretTopOffset.magnitude + gun.recoilPower * RecoilReachPerPower;
        }

        north = centerNorth + reach;
        return true;
    }
}
