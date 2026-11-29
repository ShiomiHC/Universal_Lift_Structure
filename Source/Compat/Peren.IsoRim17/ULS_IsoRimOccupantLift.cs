using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimOccupantLift
{
    internal static float OffsetYOf(Pawn pawn)
    {
        return pawn != null && ULS_PlatformPawnDraw.TryGet(pawn, out ULS_PlatformPawnDraw.Entry entry) ? entry.ViewOffset.y : 0f;
    }

    internal static float HeightOf(Pawn pawn)
    {
        return OffsetYOf(pawn) * View3D.Squash;
    }
}

[HarmonyPatch(typeof(Bridges), nameof(Bridges.LiftOf))]
internal static class Patch_IsoRimOccupantFloorLift
{
    private static void Postfix(Thing t, ref float __result)
    {
        if (t is not { Spawned: true })
        {
            return;
        }

        Pawn pawn = t switch
        {
            Pawn self => self,
            Corpse corpse => corpse.InnerPawn,
            Mote { link1.Target.Thing: Pawn { Spawned: true } host } => host,
            Mote { def.altitudeLayer: AltitudeLayer.MoteOverhead or AltitudeLayer.MetaOverlays } mote =>
                mote.Position.GetFirstPawn(mote.Map),
            _ => null
        };
        __result += ULS_IsoRimOccupantLift.HeightOf(pawn) +
                    ULS_IsoRimLiftPresenter.Instance.RuinPits.SinkOf(t is Mote ? pawn : t) +
                    ULS_IsoRimLiftPresenter.Instance.HalfOpenWalk.LiftOf(t is Mote ? pawn : t) +
                    ULS_IsoRimLiftPresenter.Instance.PlateSurface.LiftOf(t);
    }
}

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(GroundShadows), nameof(GroundShadows.Blob))]
internal static class Patch_IsoRimFigureShadowSink
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    internal static float FigureOffsetY { get; private set; }

    internal static float LoweredPlate { get; set; }

    private static bool Prefix()
    {
        return !Fallback.Missing || !Fallback.Suppresses(FigureOffsetY != 0f);
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        MethodInfo height = AccessTools.PropertyGetter(typeof(GroundShadows), "Height");
        List<int> sites = new List<int>();
        for (int i = 0; i < codes.Count; i++)
        {
            if (height != null && codes[i].Calls(height))
            {
                sites.Add(i);
            }
        }

        if (sites.Count != 1)
        {
            Fallback.MarkMissing();
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_BlobHeightSites", ULS_IsoRimLocate.Site("GroundShadows.Blob", ULS_LogText.Fragment("ULS_Log_Frag_IsoRim_BlobHeightSite")));
            return codes;
        }

        codes.Insert(sites[0] + 1, new CodeInstruction(OpCodes.Call,
            AccessTools.Method(typeof(Patch_IsoRimFigureShadowSink), nameof(Lift))));
        return codes;
    }

    private static float Lift(float height)
    {
        return height + FigureOffsetY;
    }

    [HarmonyPatch]
    internal static class FigureDraws
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(People), nameof(People.Draw));
            yield return AccessTools.Method(typeof(Animals), nameof(Animals.Draw));
            yield return AccessTools.Method(typeof(Mechs), nameof(Mechs.Draw));
        }

        private static void Prefix(Pawn __0, out float __state)
        {
            __state = FigureOffsetY;
            FigureOffsetY = ULS_IsoRimOccupantLift.OffsetYOf(__0) +
                            (ULS_IsoRimLiftPresenter.Instance.RuinPits.SinkOf(__0) +
                             ULS_IsoRimLiftPresenter.Instance.HalfOpenWalk.LiftOf(__0) +
                             ULS_IsoRimLiftPresenter.Instance.PlateSurface.LiftOf(__0) + LoweredPlate) / View3D.Squash;
        }

        private static void Finalizer(float __state)
        {
            FigureOffsetY = __state;
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(Interaction), nameof(Interaction.Bracket))]
internal static class Patch_IsoRimBracketSink
{
    private const string LiftField = "rectLift";

    public static bool Prepare()
    {
        if (AccessTools.Field(typeof(Interaction), LiftField) is { IsStatic: true } field &&
            field.FieldType == typeof(Matrix4x4))
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_BracketSinkMissing", ULS_IsoRimLocate.Member("Interaction." + LiftField));
        return false;
    }

    private static void Prefix(Thing t, out bool __state)
    {
        bool platform = ULS_PlatformIndicatorSink.TryGetBracketDisplacement(t, out float sink, out Vector3 offset) &&
                    (sink != 0f || offset != Vector3.zero);
        float rise = ULS_IsoRimLiftPresenter.Instance.RuinPits.SinkOf(t) +
                     ULS_IsoRimLiftPresenter.Instance.HalfOpenWalk.LiftOf(t) +
                     ULS_IsoRimLiftPresenter.Instance.PlateSurface.LiftOf(t);
        __state = platform || rise != 0f;
        if (__state)
        {
            Vector3 shift = platform ? offset - new Vector3(0f, 0f, sink) : Vector3.zero;
            shift.y += rise / View3D.Squash;
            AccessTools.StaticFieldRefAccess<Matrix4x4>(typeof(Interaction), LiftField) = Matrix4x4.Translate(shift);
        }
    }

    private static void Finalizer(bool __state)
    {
        if (__state)
        {
            AccessTools.StaticFieldRefAccess<Matrix4x4>(typeof(Interaction), LiftField) = Matrix4x4.identity;
        }
    }
}

[ULS_PresentationPatch(staticAppearance: true)]
[HarmonyPatch]
internal static class Patch_IsoRimSelectionRingPitFloor
{
    private const string RingsType = "IsoRim.SelectionRings";

    private static MethodBase TargetMethod()
    {
        return AccessTools.Method(AccessTools.TypeByName(RingsType), "Draw");
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        List<int> sites = new List<int>();
        for (int i = 0; i < codes.Count; i++)
        {
            if (codes[i].opcode == OpCodes.Ldfld && codes[i].operand is FieldInfo { Name: "y" } field &&
                field.DeclaringType?.Name == "Ring")
            {
                sites.Add(i);
            }
        }

        if (sites.Count != 1)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_RingHeightSites", ULS_IsoRimLocate.Site("SelectionRings.Draw", ULS_LogText.Fragment("ULS_Log_Frag_IsoRim_RingHeightSite")));
            return codes;
        }

        codes.InsertRange(sites[0] + 1, new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Patch_IsoRimSelectionRingPitFloor), nameof(AbovePitFloor)))
        });
        return codes;
    }

    internal static float AbovePitFloor(float ground, Pawn pawn)
    {
        Thing standing = pawn?.SpawnedParentOrMe;
        if (standing is not { Spawned: true })
        {
            return ground;
        }

        float pit = ULS_IsoRimLiftPresenter.Instance.RuinPits.SinkOf(standing);
        return pit != 0f ? ground + ULS_IsoRimRuinPits.FloorEdge * (pit / -ULS_IsoRimRuinPits.Depth) : ground;
    }
}
