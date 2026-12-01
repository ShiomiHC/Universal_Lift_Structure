using System.Reflection;
using System.Reflection.Emit;
using Verse.AI;

namespace Universal_Lift_Structure;

internal static class ULS_PlatformIndicatorPatches
{
    internal static bool Present(Type type, string method, Type[] args, params string[] fields)
    {
        return AccessTools.Method(type, method, args) != null &&
               fields.All(field => AccessTools.Field(type, field) != null);
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(GenMapUI), nameof(GenMapUI.LabelDrawPosFor), typeof(Thing), typeof(float))]
internal static class Patch_PlatformIndicators_LabelDrawPos
{
    public static bool Prepare()
    {
        MethodInfo method = AccessTools.Method(typeof(GenMapUI), nameof(GenMapUI.LabelDrawPosFor),
            new[] { typeof(Thing), typeof(float) });
        if (method == null ||
            !method.GetParameters().Select(parameter => parameter.Name).SequenceEqual(new[] { "thing", "worldOffsetZ" }))
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformIndicators_LabelDrawPosMissing", ULS_LogLocate.VanillaMember("GenMapUI.LabelDrawPosFor(Thing, float) / thing / worldOffsetZ"));
            return false;
        }

        return true;
    }

    private static void Prefix(Thing thing, ref float worldOffsetZ)
    {
        if (ULS_PlatformIndicatorSink.TryGetSink(thing, out float sink))
        {
            worldOffsetZ -= sink;
        }
    }

    private static void Postfix(Thing thing, ref Vector2 __result)
    {
        if (ULS_PlatformIndicatorSink.TryGetDisplacement(thing, out _, out Vector3 offset) && offset != Vector3.zero)
        {
            __result += ULS_PlatformIndicatorSink.GuiShift(thing.DrawPos, offset);
        }
    }
}

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(SelectionDrawer), nameof(SelectionDrawer.DrawSelectionBracketFor))]
internal static class Patch_PlatformIndicators_SelectionBracket
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    private static bool Prefix(object obj)
    {
        return !Fallback.Missing || !Fallback.Suppresses(ULS_PlatformIndicatorSink.BracketSinking(obj));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = instructions.ToList();
        MethodInfo getValue = AccessTools.PropertyGetter(typeof(Vector3?), nameof(Nullable<Vector3>.Value));
        List<int> sites = new List<int>();
        for (int i = 0; i < codes.Count; i++)
        {
            if (codes[i].Calls(getValue))
            {
                sites.Add(i);
            }
        }

        if (sites.Count != 1)
        {
            Fallback.MarkMissing();
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformIndicators_BracketValueSites", ULS_LogLocate.VanillaSite("SelectionDrawer.DrawSelectionBracketFor", ULS_LogText.Fragment("ULS_Log_Frag_PlatformIndicators_BracketValueSite")));
            return codes;
        }

        codes.InsertRange(sites[0] + 1, new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Call,
                AccessTools.Method(typeof(ULS_PlatformIndicatorSink), nameof(ULS_PlatformIndicatorSink.LowerBracketCenter)))
        });
        return codes;
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(MoteAttachLink), nameof(MoteAttachLink.UpdateDrawPos))]
internal static class Patch_PlatformIndicators_MoteAttachLink
{
    private static AccessTools.StructFieldRef<MoteAttachLink, Vector3> lastDrawPos;

    public static bool Prepare()
    {
        if (ULS_PlatformIndicatorPatches.Present(typeof(MoteAttachLink), nameof(MoteAttachLink.UpdateDrawPos),
                Type.EmptyTypes, "lastDrawPosInt"))
        {
            lastDrawPos ??= AccessTools.StructFieldRefAccess<MoteAttachLink, Vector3>("lastDrawPosInt");
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformIndicators_MoteAttachLinkMissing", ULS_LogLocate.VanillaMember("MoteAttachLink.UpdateDrawPos / lastDrawPosInt"));
        return false;
    }

    private static void Postfix(ref MoteAttachLink __instance)
    {
        if (__instance.Target.Thing is Pawn { Spawned: true } pawn &&
            ULS_PlatformIndicatorSink.TryGetDisplacement(pawn, out float sink, out Vector3 offset))
        {
            ref Vector3 position = ref lastDrawPos(ref __instance);
            position.z -= sink;
            position += offset;
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(Thing), nameof(Thing.DynamicDrawPhase))]
internal static class Patch_PlatformIndicators_LoweredPawnMote
{
    public static bool Prepare()
    {
        if (ULS_PlatformIndicatorPatches.Present(typeof(Thing), nameof(Thing.DynamicDrawPhase), new[] { typeof(DrawPhase) }))
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformIndicators_LoweredPawnMoteMissing", ULS_LogLocate.VanillaMember("Thing.DynamicDrawPhase(DrawPhase)"));
        return false;
    }

    private static bool Prefix(Thing __instance)
    {
        return __instance is not Mote { link1.Target.Thing: Pawn { ParentHolder: ULS_LegacyControllerHolder or Thing_ULS_ControllerContainer } };
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(FleckManager), nameof(FleckManager.CreateFleck))]
internal static class Patch_PlatformIndicators_MetaFleck
{
    public static bool Prepare()
    {
        if (ULS_PlatformIndicatorPatches.Present(typeof(FleckManager), nameof(FleckManager.CreateFleck),
                new[] { typeof(FleckCreationData) }, "parent"))
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformIndicators_MetaFleckMissing", ULS_LogLocate.VanillaMember("FleckManager.CreateFleck(FleckCreationData) / parent"));
        return false;
    }

    private static void Prefix(FleckManager __instance, ref FleckCreationData fleckData)
    {
        if (fleckData.def is not { altitudeLayer: AltitudeLayer.MetaOverlays } || __instance.parent is not { } map)
        {
            return;
        }

        IntVec3 cell = fleckData.spawnPosition.ToIntVec3();
        if (cell.InBounds(map) && cell.GetFirstPawn(map) is { } pawn &&
            ULS_PlatformIndicatorSink.TryGetSink(pawn, out float sink))
        {
            fleckData.spawnPosition.z -= sink;
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(OverlayDrawer), nameof(OverlayDrawer.DrawOverlay))]
internal static class Patch_PlatformIndicators_Overlay
{
    public static bool Prepare()
    {
        if (ULS_PlatformIndicatorPatches.Present(typeof(OverlayDrawer), nameof(OverlayDrawer.DrawOverlay),
                new[] { typeof(Thing), typeof(OverlayTypes) }))
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformIndicators_OverlayMissing", ULS_LogLocate.VanillaMember("OverlayDrawer.DrawOverlay"));
        return false;
    }

    private static bool Prefix(Thing t)
    {
        return !ULS_PlatformIndicatorSink.InFlight(t);
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(SilhouetteUtility), nameof(SilhouetteUtility.DrawGUISilhouette))]
internal static class Patch_PlatformIndicators_Silhouette
{
    public static bool Prepare()
    {
        if (ULS_PlatformIndicatorPatches.Present(typeof(SilhouetteUtility), nameof(SilhouetteUtility.DrawGUISilhouette),
                new[] { typeof(Thing) }))
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformIndicators_SilhouetteMissing", ULS_LogLocate.VanillaMember("SilhouetteUtility.DrawGUISilhouette"));
        return false;
    }

    private static bool Prefix(Thing thing)
    {
        return !ULS_PlatformIndicatorSink.InFlight(thing);
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(Pawn_RopeTracker), nameof(Pawn_RopeTracker.RopingDraw))]
internal static class Patch_PlatformIndicators_Rope
{
    public static bool Prepare()
    {
        if (ULS_PlatformIndicatorPatches.Present(typeof(Pawn_RopeTracker), nameof(Pawn_RopeTracker.RopingDraw), Type.EmptyTypes,
                "pawn", "ropedTo"))
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformIndicators_RopeMissing", ULS_LogLocate.VanillaMember("Pawn_RopeTracker.RopingDraw / pawn / ropedTo"));
        return false;
    }

    private static bool Prefix(Pawn ___pawn, LocalTargetInfo ___ropedTo)
    {
        return !ULS_PlatformIndicatorSink.InFlight(___pawn) &&
               !(___ropedTo.HasThing && ULS_PlatformIndicatorSink.InFlight(___ropedTo.Thing));
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(PawnPath), nameof(PawnPath.DrawPath))]
internal static class Patch_PlatformIndicators_Path
{
    public static bool Prepare()
    {
        if (ULS_PlatformIndicatorPatches.Present(typeof(PawnPath), nameof(PawnPath.DrawPath), new[] { typeof(Pawn) }))
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformIndicators_PathMissing", ULS_LogLocate.VanillaMember("PawnPath.DrawPath"));
        return false;
    }

    private static bool Prefix(Pawn pathingPawn)
    {
        return !ULS_PlatformIndicatorSink.InFlight(pathingPawn);
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.DrawLinesBetweenTargets))]
internal static class Patch_PlatformIndicators_JobLines
{
    public static bool Prepare()
    {
        if (ULS_PlatformIndicatorPatches.Present(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.DrawLinesBetweenTargets),
                Type.EmptyTypes, "pawn"))
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformIndicators_JobLinesMissing", ULS_LogLocate.VanillaMember("Pawn_JobTracker.DrawLinesBetweenTargets / pawn"));
        return false;
    }

    private static bool Prefix(Pawn ___pawn)
    {
        return !ULS_PlatformIndicatorSink.InFlight(___pawn);
    }
}
