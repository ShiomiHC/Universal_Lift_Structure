using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimShotHeight
{
    internal static float Shift(Thing thing)
    {
        if (!ULS_IsoRimTakeover.FrameModelView || thing is not { Spawned: true })
        {
            return 0f;
        }

        ULS_IsoRimLiftPresenter presenter = ULS_IsoRimLiftPresenter.Instance;
        if (thing is Pawn pawn)
        {
            return ULS_IsoRimOccupantLift.HeightOf(pawn) + presenter.PlateSurface.LiftOf(pawn);
        }

        ULS_IsoRimLiftIndex index = presenter.Index;
        return index.Presents(thing) &&
               (thing is Building building && index.TryGetRun(building, out ULS_GroupLiftRun run) ||
                index.TryGetContentRun(thing, out run)) &&
               ULS_PlatformContentDraw.TryGetMapSideDisplacement(thing.Map, run, out _, out Vector3 offset)
            ? offset.y * View3D.Squash + presenter.PlateSurface.LiftOf(thing)
            : 0f;
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(Projectiles), "BeginTip", new[] { typeof(Thing), typeof(Thing), typeof(float) })]
internal static class Patch_IsoRimWeaponGround
{
    private static bool Prepare()
    {
        if (AccessTools.Method(typeof(Projectiles), "BeginTip",
                new[] { typeof(Thing), typeof(Thing), typeof(float) }) != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_ShotHeightMissing",
            ULS_IsoRimLocate.Member("Projectiles.BeginTip"));
        return false;
    }

    private static void Prefix(Thing __0, ref float __2)
    {
        if (DrawHook.floor)
        {
            __2 -= ULS_IsoRimShotHeight.Shift(__0) / View3D.Squash;
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(Projectiles), "FigureTipAt",
    new[] { typeof(Thing), typeof(Thing), typeof(Vector3), typeof(Vector3) })]
internal static class Patch_IsoRimFigureTipAt
{
    private static bool Prepare()
    {
        if (AccessTools.Method(typeof(Projectiles), "FigureTipAt",
                new[] { typeof(Thing), typeof(Thing), typeof(Vector3), typeof(Vector3) }) != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_ShotHeightMissing",
            ULS_IsoRimLocate.Member("Projectiles.FigureTipAt"));
        return false;
    }

    private static void Prefix(Thing __0, ref Vector3 __2, ref Vector3 __3)
    {
        float shift = ULS_IsoRimShotHeight.Shift(__0);
        __2.y += shift;
        __3.y += shift;
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(Projectiles), "FigureTip", new[] { typeof(Thing), typeof(Thing), typeof(Matrix4x4) })]
internal static class Patch_IsoRimFigureTip
{
    private static bool Prepare()
    {
        if (AccessTools.Method(typeof(Projectiles), "FigureTip",
                new[] { typeof(Thing), typeof(Thing), typeof(Matrix4x4) }) != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_ShotHeightMissing",
            ULS_IsoRimLocate.Member("Projectiles.FigureTip"));
        return false;
    }

    private static void Prefix(Thing __0, ref Matrix4x4 __2) => __2.m13 += ULS_IsoRimShotHeight.Shift(__0);
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(Projectiles), "Muzzle",
    new[] { typeof(Thing), typeof(ThingDef), typeof(Vector3), typeof(Vector3) })]
internal static class Patch_IsoRimMuzzle
{
    private static bool Prepare()
    {
        if (AccessTools.Method(typeof(Projectiles), "Muzzle",
                new[] { typeof(Thing), typeof(ThingDef), typeof(Vector3), typeof(Vector3) }) != null &&
            AccessTools.Method(typeof(Projectiles), "CardTip",
                new[] { typeof(Thing), typeof(ThingDef), typeof(Vector3).MakeByRefType() }) != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_ShotHeightMissing",
            ULS_IsoRimLocate.Member("Projectiles.Muzzle / CardTip"));
        return false;
    }

    private static void Postfix(Thing __0, ThingDef __1, ref Vector3 __result)
    {
        if (__0 is not Pawn || !Projectiles.CardTip(__0, __1, out _))
        {
            __result.y += ULS_IsoRimShotHeight.Shift(__0);
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(Projectiles), "Begin", new[] { typeof(Projectile) })]
internal static class Patch_IsoRimFlightHeight
{
    private static MethodInfo AimHeight =>
        AccessTools.Method(typeof(Projectiles), "AimHeight", new[] { typeof(Projectile) });

    private static MethodInfo MuzzleHeight =>
        AccessTools.Method(typeof(Projectiles), "MuzzleHeight", new[] { typeof(Thing) });

    private static bool Prepare()
    {
        if (AccessTools.Method(typeof(Projectiles), "Begin",
                new[] { typeof(Projectile) }) != null &&
            AimHeight != null && MuzzleHeight != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_ShotHeightMissing",
            ULS_IsoRimLocate.Member("Projectiles.Begin / AimHeight / MuzzleHeight"));
        return false;
    }

    private static float Start(Thing owner) => Projectiles.MuzzleHeight(owner) + ULS_IsoRimShotHeight.Shift(owner);

    private static float End(Projectile p)
    {
        Thing target = p.usedTarget.Thing;
        if (target == null && p.intendedTarget.HasThing && p.intendedTarget.Cell.InHorDistOf(p.usedTarget.Cell, 4f))
        {
            target = p.intendedTarget.Thing;
        }

        return Projectiles.AimHeight(p) + ULS_IsoRimShotHeight.Shift(target);
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo start = MuzzleHeight;
        MethodInfo end = AimHeight;
        List<CodeInstruction> codes = new(instructions);
        if (!codes.Exists(code => code.Calls(start)) || !codes.Exists(code => code.Calls(end)))
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_ShotHeightMissing",
                ULS_IsoRimLocate.Member("Projectiles.Begin → MuzzleHeight / AimHeight"));
            return codes;
        }

        foreach (CodeInstruction code in codes)
        {
            if (code.Calls(start) || code.Calls(end))
            {
                code.operand = AccessTools.Method(typeof(Patch_IsoRimFlightHeight), code.Calls(start) ? nameof(Start) : nameof(End));
            }
        }

        return codes;
    }
}
