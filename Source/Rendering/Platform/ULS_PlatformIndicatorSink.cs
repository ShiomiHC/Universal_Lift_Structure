namespace Universal_Lift_Structure;

internal static class ULS_PlatformIndicatorSink
{
    internal static bool InFlight(Thing thing)
    {
        return TryGetSink(thing, out _);
    }

    internal static bool TryGetSink(Thing thing, out float sink)
    {
        return TryGetDisplacement(thing, out sink, out _);
    }

    internal static bool TryGetDisplacement(Thing thing, out float sink, out Vector3 offset)
    {
        sink = 0f;
        offset = default;
        if (thing is Pawn pawn)
        {
            if (!ULS_PlatformPawnDraw.TryGet(pawn, out ULS_PlatformPawnDraw.Entry entry))
            {
                return false;
            }

            sink = entry.sink;
            offset = entry.Offset;
            return true;
        }

        if (ULS_DrawSuppression.TryGetPlatformContentRun(thing, out ULS_GroupLiftRun run))
        {
            return ULS_PlatformContentDraw.TryGetMapSideDisplacement(thing.Map, run, out sink, out offset);
        }

        return thing is Building { Spawned: true } building and not Building_LiftController &&
               ULS_MapComps.TryGet(thing.Map, out ULS_ControllerGroupMapComponent groupComp, out _) &&
               groupComp.RenderView.TryGetPlatformStructureRun(building, out ULS_GroupLiftRun structureRun) &&
               ULS_PlatformContentDraw.TryGetMapSideDisplacement(thing.Map, structureRun, out sink, out offset);
    }

    internal static bool Sinking(object obj)
    {
        return obj is Thing thing && TryGetDisplacement(thing, out float sink, out Vector3 offset) &&
               (sink != 0f || offset != Vector3.zero);
    }

    internal static bool TryGetBracketDisplacement(Thing thing, out float sink, out Vector3 offset)
    {
        if (thing is Pawn pawn && ULS_PlatformPawnDraw.TryGet(pawn, out ULS_PlatformPawnDraw.Entry entry))
        {
            sink = entry.sink;
            offset = entry.Displacement;
            return true;
        }

        if (TryGetDisplacement(thing, out sink, out offset))
        {
            return true;
        }

        if (thing is not Building_LiftController { Spawned: true } controller ||
            !ULS_MapComps.TryGet(thing.Map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            return false;
        }

        ULS_GroupLiftRun run = ULS_LiftPresentation.AnimationActive(groupComp.map)
            ? groupComp.LiftRuns.TryGetLiftRun(controller.ControllerGroupId)
            : null;
        return run != null && ULS_PlatformContentDraw.TryGetMapSideDisplacement(thing.Map, run, out _, out offset);
    }

    internal static Vector2 GuiShift(Vector3 p, Vector3 offset)
    {
        Camera camera = Find.Camera;
        Vector3 from = camera.WorldToScreenPoint(p);
        Vector3 to = camera.WorldToScreenPoint(p + offset);
        float scale = Prefs.UIScale;
        return new Vector2((to.x - from.x) / scale, -(to.y - from.y) / scale);
    }

    internal static Vector3 LowerBracketCenter(Vector3 center, object obj)
    {
        if (obj is Thing thing && TryGetBracketDisplacement(thing, out float sink, out Vector3 offset))
        {
            center.z -= sink;
            center += offset;
        }

        return center;
    }
}
