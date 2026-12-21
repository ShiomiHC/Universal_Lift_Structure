namespace Universal_Lift_Structure;

public static partial class ULS_LiftClipRenderer
{
    private const string OwnDrawMeshName = "uls_lift_clip_own_draw";

    private readonly record struct OwnDrawn(Mesh mesh, Matrix4x4 local, Material material);

    [ULS_ScratchBuffer]
    private static readonly List<OwnDrawn> ownDrawn = new();

    [ULS_ScratchBuffer]
    private static readonly List<(Mesh mesh, Matrix4x4 matrix, Material material)> ownSubmitted = new();

    [ULS_ScratchBuffer]
    private static readonly List<(Mesh mesh, Matrix4x4 matrix, Material material)> ownFlames = new();

    [ULS_ScratchBuffer]
    private static Building linkMaskBuilding;

    [ULS_ScratchBuffer]
    private static Building_LiftController linkMaskOwner;

    [ULS_ScratchBuffer]
    private static Map linkMaskMap;

    private static IntVec3 linkMaskRoot;
    private static IntVec3 linkMaskOrigin;

    private static readonly HashSet<ThingDef> ownDrawFailed = new();

    internal static bool IsOwnDrawFailedEmpty => ownDrawFailed.Count == 0;

    internal static void ClearOwnDrawFailed()
    {
        ownDrawFailed.Clear();
    }

    private static bool CaptureOwnDraw(ThingWithComps thing, Rot4 rot, bool compsOnly = false)
    {
        ownDrawn.Clear();
        ULS_OwnDraw own = compsOnly ? ULS_OwnDrawers.OfComps(thing) : ULS_OwnDrawers.Of(thing);
        if (own == ULS_OwnDraw.None || !TryCaptureOwnDraw(thing, rot, own, compsOnly))
        {
            return !CompsPreventDrawing(thing);
        }

        return thing.def.drawerType is DrawerType.MapMeshOnly or DrawerType.MapMeshAndRealTime &&
               (own & ULS_OwnDraw.Print) == 0 ||
               ownDrawn.Count == 0 && !thing.def.dontPrint && !CompsPreventDrawing(thing);
    }

    private static void AppendOwnDrawn(bool below, float southLineRel, float altitude, List<ULS_LiftPart> parts)
    {
        for (int i = 0; i < ownDrawn.Count; i++)
        {
            OwnDrawn piece = ownDrawn[i];
            if (piece.local.m13 < 0f != below)
            {
                continue;
            }

            Matrix4x4 local = piece.local;
            local.m13 += altitude;
            parts.Add(new ULS_LiftPart(piece.mesh, local, piece.material, 0, southLineRel, OwnDrawMeshName));
        }

        if (!below)
        {
            ownDrawn.Clear();
        }
    }

    private static void AppendCompDrawParts(ThingWithComps thing, Rot4 rot, float southLineRel, float altitude,
        List<ULS_LiftPart> parts)
    {
        CaptureOwnDraw(thing, rot, compsOnly: true);
        AppendOwnDrawn(below: true, southLineRel, altitude, parts);
        AppendOwnDrawn(below: false, southLineRel, altitude, parts);
    }

    private static bool TryCollectLinkedOwnPrint(Building building, Rot4 rot, IntVec3 rootCell, Map map,
        float southLineRel, List<ULS_LiftPart> parts, Building_LiftController cachedLinkMaskOwner)
    {
        if (building.def.drawerType is not (DrawerType.MapMeshOnly or DrawerType.MapMeshAndRealTime) ||
            building.def.dontPrint)
        {
            return false;
        }

        linkMaskBuilding = building;
        linkMaskOwner = cachedLinkMaskOwner;
        linkMaskMap = map;
        linkMaskRoot = rootCell;
        linkMaskOrigin = building.Position;
        bool captured;
        try
        {
            captured = TryCaptureOwnDraw(building, rot, ULS_OwnDrawers.Of(building) | ULS_OwnDraw.Print,
                compsOnly: false);
        }
        finally
        {
            linkMaskBuilding = null;
            linkMaskOwner = null;
            linkMaskMap = null;
        }

        if (!captured || ownDrawn.Count == 0)
        {
            ownDrawn.Clear();
            return false;
        }

        AppendOwnDrawn(below: true, southLineRel, 0f, parts);
        AppendOwnDrawn(below: false, southLineRel, 0f, parts);
        return true;
    }

    internal static bool TryGetTransitLinkMask(Thing thing, IntVec3 cell, out int mask)
    {
        if (linkMaskBuilding == null || !ReferenceEquals(thing, linkMaskBuilding))
        {
            mask = 0;
            return false;
        }

        mask = ResolveLinkMask(linkMaskOwner, linkMaskBuilding, cell - linkMaskOrigin + linkMaskRoot, linkMaskMap,
            linkMaskRoot);
        return true;
    }

    private static bool TryCaptureOwnDraw(ThingWithComps thing, Rot4 rot, ULS_OwnDraw own, bool compsOnly)
    {
        ownDrawn.Clear();
        Map map = thing.MapHeld;
        if (map == null || ownDrawFailed.Contains(thing.def))
        {
            return false;
        }

        bool posed = !thing.Spawned || thing.Rotation != rot;
        if (posed && !ULS_ContainedPose.Available)
        {
            return false;
        }

        IntVec3 cell = thing.Position;
        Vector3 center = GenThing.TrueCenter(cell, rot, thing.def.Size, thing.def.Altitude);
        using ULS_ContainedPose pose = posed ? new ULS_ContainedPose(thing, map, cell, rot) : default;
        ULS_DrawCompatHooks.OwnDrawBegin?.Invoke();
        try
        {
            if ((own & ULS_OwnDraw.Print) != 0)
            {
                CapturePrints(thing, map, center, compsOnly);
            }

            if ((own & ULS_OwnDraw.Draw) != 0)
            {
                CaptureDraws(thing, center, compsOnly);
            }
        }
        catch (Exception e)
        {
            ownDrawn.Clear();
            ownDrawFailed.Add(thing.def);
            ULS_LogText.Report("ULS_Log_Warning_Visual_OwnDraw_Threw", thing.def.defName, e);
            return false;
        }
        finally
        {
            ULS_DrawCompatHooks.OwnDrawEnd?.Invoke();
        }

        SortByAltitude(ownDrawn);
        return true;
    }

    private static void CapturePrints(ThingWithComps thing, Map map, Vector3 center, bool compsOnly)
    {
        SectionLayer_ThingsGeneral layer = map.GetComponent<ULS_ControllerGroupMapComponent>().HeldReprint.HeldPrintDraft;
        ClearSubMeshes(layer);
        try
        {
            using (ULS_DrawCapture.SourceMaterials())
            {
                if (compsOnly)
                {
                    foreach (ThingComp comp in thing.AllComps)
                    {
                        if ((ULS_OwnDrawers.OfComp(comp) & ULS_OwnDraw.Print) != 0)
                        {
                            comp.PostPrintOnto(layer);
                        }
                    }
                }
                else
                {
                    thing.Print(layer);
                }
            }

            float wire = AltitudeLayer.SmallWire.AltitudeFor();
            bool wires = thing.TryGetComp<CompPower>()?.connectParent != null;
            foreach (LayerSubMesh sub in layer.subMeshes)
            {
                if (sub.verts.Count == 0 || IsShadowOrGlow(sub.material))
                {
                    continue;
                }

                for (int i = 0; i + 3 < sub.verts.Count && i + 3 < sub.uvs.Count; i += 4)
                {
                    if (!wires || MathF.Abs(sub.verts[i].y - wire) > 0.0001f)
                    {
                        AddPrintedPlane(sub, i, center);
                    }
                }
            }
        }
        finally
        {
            ClearSubMeshes(layer);
        }
    }

    private static void AddPrintedPlane(LayerSubMesh sub, int at, Vector3 center)
    {
        Vector3 southWest = sub.verts[at];
        Vector3 northWest = sub.verts[at + 1];
        Vector3 northEast = sub.verts[at + 2];
        Vector3 southEast = sub.verts[at + 3];
        float dx = southEast.x - southWest.x;
        float dz = southEast.z - southWest.z;
        Vector2 size = new Vector2(Snap(MathF.Sqrt(dx * dx + dz * dz)),
            Snap(MathF.Sqrt((northWest.x - southWest.x) * (northWest.x - southWest.x) +
                            (northWest.z - southWest.z) * (northWest.z - southWest.z))));
        if (!(size.x > 0f) || !(size.y > 0f))
        {
            return;
        }

        float angle = MathF.Round(MathF.Atan2(-dz, dx) * (180f / MathF.PI), 2);
        Vector3 position = new Vector3(Snap((southWest.x + northEast.x) * 0.5f - center.x), southWest.y - center.y,
            Snap((southWest.z + northEast.z) * 0.5f - center.z));
        bool flip = sub.uvs[at].x > sub.uvs[at + 3].x;
        ownDrawn.Add(new OwnDrawn(flip ? MeshPool.GridPlaneFlip(size) : MeshPool.GridPlane(size),
            Matrix4x4.TRS(position, angle == 0f ? Quaternion.identity : Quaternion.AngleAxis(angle, Vector3.up),
                Vector3.one), sub.material));
    }

    private static float Snap(float value)
    {
        return MathF.Round(value * 4096f) / 4096f;
    }

    private static void CaptureDraws(ThingWithComps thing, Vector3 center, bool compsOnly)
    {
        ownSubmitted.Clear();
        ownFlames.Clear();
        using (new ULS_DrawCapture.Scope(ownSubmitted))
        {
            if (compsOnly)
            {
                foreach (ThingComp comp in thing.AllComps)
                {
                    if ((ULS_OwnDrawers.OfComp(comp) & ULS_OwnDraw.Draw) != 0)
                    {
                        comp.DrawAt(center);
                        comp.PostDraw();
                    }
                }
            }
            else
            {
                thing.DynamicDrawPhaseAt(DrawPhase.Draw, center);
            }
        }

        if (!compsOnly)
        {
            using (new ULS_DrawCapture.Scope(ownFlames))
            {
                foreach (ThingComp comp in thing.AllComps)
                {
                    if (comp is CompFireOverlayBase)
                    {
                        comp.PostDraw();
                    }
                }
            }
        }

        Material turretTop = thing is Building_TurretGun turret ? turret.TurretTopMaterial : null;
        float ceiling = AltitudeLayer.Weather.AltitudeFor();
        Matrix4x4 toCenter = Matrix4x4.Translate(-center);
        foreach ((Mesh mesh, Matrix4x4 matrix, Material material) in ownSubmitted)
        {
            if (matrix.m13 >= ceiling || IsShadowOrGlow(material) || ReferenceEquals(material, turretTop) ||
                IsFlame(material))
            {
                continue;
            }

            ownDrawn.Add(new OwnDrawn(mesh, toCenter * matrix, material));
        }

        ownSubmitted.Clear();
        ownFlames.Clear();
    }

    private static bool IsFlame(Material material)
    {
        for (int i = 0; i < ownFlames.Count; i++)
        {
            if (ReferenceEquals(ownFlames[i].material, material))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsShadowOrGlow(Material material)
    {
        return material == null || material == MatBases.SunShadow || material == MatBases.SunShadowFade ||
               material == MatBases.EdgeShadow || material.shader == ShaderTypeDefOf.MoteGlow.Shader;
    }

    private static void ClearSubMeshes(SectionLayer layer)
    {
        foreach (LayerSubMesh sub in layer.subMeshes)
        {
            if (sub.verts.Count > 0 || sub.tris.Count > 0)
            {
                sub.Clear(MeshParts.All);
            }
        }
    }

    private static void SortByAltitude(List<OwnDrawn> pieces)
    {
        for (int i = 1; i < pieces.Count; i++)
        {
            OwnDrawn piece = pieces[i];
            int at = i;
            while (at > 0 && pieces[at - 1].local.m13 > piece.local.m13)
            {
                pieces[at] = pieces[at - 1];
                at--;
            }

            pieces[at] = piece;
        }
    }
}
