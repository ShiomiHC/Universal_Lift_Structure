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

        return ULS_DrawSuppression.TryGetPlatformContentRun(thing, out ULS_GroupLiftRun run) &&
               ULS_PlatformContentDraw.TryGetMapSideDisplacement(thing.Map, run, out sink, out offset);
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

        if (thing is not Building { Spawned: true } building ||
            !ULS_MapComps.TryGet(thing.Map, out ULS_ControllerGroupMapComponent groupComp, out _))
        {
            return false;
        }

        if (building is Building_LiftController controller)
        {
            ULS_GroupLiftRun run = ULS_LiftPresentation.AnimationActive
                ? groupComp.TryGetLiftRun(controller.ControllerGroupId)
                : null;
            return run != null && ULS_PlatformContentDraw.TryGetMapSideDisplacement(thing.Map, run, out _, out offset);
        }

        return groupComp.TryGetPlatformStructureRun(building, out ULS_GroupLiftRun structureRun) &&
               ULS_PlatformContentDraw.TryGetMapSideDisplacement(thing.Map, structureRun, out sink, out offset);
    }

    internal static bool BracketSinking(object obj)
    {
        return obj is Thing thing && TryGetBracketDisplacement(thing, out float sink, out Vector3 offset) &&
               (sink != 0f || offset != Vector3.zero);
    }

    internal static Vector2 GuiShift(Vector3 p, Vector3 offset)
    {
        Camera camera = Find.Camera;
        Vector3 from = camera.WorldToScreenPoint(p);
        Vector3 to = camera.WorldToScreenPoint(p + offset);
        float scale = Prefs.UIScale;
        return new Vector2((to.x - from.x) / scale, -(to.y - from.y) / scale);
    }

    internal static bool ProbeEnabled;
    internal static int ProbeBracketHits;
    internal static int ProbeBracketThingId = -1;
    internal static Vector3 ProbeBracketBefore;
    internal static Vector3 ProbeBracketAfter;

    internal static void ResetProbe()
    {
        ProbeBracketHits = 0;
        ProbeBracketThingId = -1;
        ProbeBracketBefore = default;
        ProbeBracketAfter = default;
    }

    internal static Vector3 LowerBracketCenter(Vector3 center, object obj)
    {
        Vector3 before = center;
        if (obj is Thing thing && TryGetBracketDisplacement(thing, out float sink, out Vector3 offset))
        {
            center.z -= sink;
            center += offset;
        }

        if (ProbeEnabled)
        {
            ProbeBracketHits++;
            ProbeBracketThingId = (obj as Thing)?.thingIDNumber ?? -1;
            ProbeBracketBefore = before;
            ProbeBracketAfter = center;
        }

        return center;
    }
}
