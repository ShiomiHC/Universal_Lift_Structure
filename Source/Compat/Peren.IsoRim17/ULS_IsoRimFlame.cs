using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[ULS_PresentationPatch]
[HarmonyPatch]
internal static class Patch_IsoRimFlameLift
{
    private static MethodInfo liveFlameMethod;

    private static MethodInfo campfireMethod;

    private static Action<Thing, float> liveFlame;

    private static Action<Thing, float, float> campfire;

    private static AccessTools.FieldRef<ThingDef> campfireDef;

    private static Vector3 shift;

    private static int standInId = -1;

    private static bool Prepare()
    {
        liveFlameMethod = AccessTools.Method(typeof(Effects), "LiveFlame", new[] { typeof(Thing), typeof(float) });
        campfireMethod = AccessTools.Method(typeof(Effects), "Campfire",
            new[] { typeof(Thing), typeof(float), typeof(float) });
        FieldInfo campfireField = AccessTools.Field(typeof(Effects), "campfire");
        if (liveFlameMethod == null || campfireMethod == null || campfireField?.FieldType != typeof(ThingDef))
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_FlameTargetsMissing", ULS_IsoRimLocate.Member("Effects.LiveFlame / Campfire / campfire"));
            liveFlameMethod = null;
            campfireMethod = null;
            return false;
        }

        liveFlame = AccessTools.MethodDelegate<Action<Thing, float>>(liveFlameMethod);
        campfire = AccessTools.MethodDelegate<Action<Thing, float, float>>(campfireMethod);
        campfireDef = AccessTools.StaticFieldRefAccess<ThingDef>(campfireField);
        return true;
    }

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return liveFlameMethod;
        yield return campfireMethod;
    }

    private static void Prefix(Thing __0)
    {
        if (standInId < 0)
        {
            shift = ShiftFor(__0);
        }
    }

    private static void Finalizer()
    {
        if (standInId < 0)
        {
            shift = Vector3.zero;
        }
    }

    private static Vector3 ShiftFor(Thing t)
    {
        ULS_IsoRimLiftIndex index = ULS_IsoRimLiftPresenter.Instance.Index;
        if (!index.Presents(t) ||
            !(t is Building building && index.TryGetRun(building, out ULS_GroupLiftRun run) ||
              index.TryGetContentRun(t, out run)))
        {
            return Vector3.zero;
        }

        return ULS_PlatformContentDraw.TryGetMapSideDisplacement(t.Map, run, out _, out Vector3 displacement)
            ? displacement
            : Vector3.zero;
    }

    internal static void DrawStaged(Map map, Thing thing, IntVec3 cell, Rot4 rot, Vector3 offset)
    {
        if (liveFlame == null || thing.Spawned || !Effects.Animates(thing.def) || Find.TickManager == null ||
            !ULS_IsoRimLiftBake.CanStage())
        {
            return;
        }

        float time = Find.TickManager.TicksGame / 60f;
        ULS_IsoRimLiftBake.StagedThing staged = default;
        bool posed = false;
        try
        {
            staged = ULS_IsoRimLiftBake.StagePose(map, thing, cell, rot);
            posed = true;
            standInId = thing.thingIDNumber;
            shift = offset;
            if (thing.def == campfireDef())
            {
                float wind = map.windManager != null ? Math.Clamp(map.windManager.WindSpeed, 0f, 2f) : 0.5f;
                campfire(thing, time, wind);
            }
            else
            {
                liveFlame(thing, time);
            }
        }
        finally
        {
            standInId = -1;
            shift = Vector3.zero;
            if (posed)
            {
                ULS_IsoRimLiftBake.UnstagePose(staged);
            }
        }
    }

    [HarmonyPatch(typeof(DynamicModels), nameof(DynamicModels.DrawLocal))]
    internal static class DrawLocalShift
    {
        private static void Prefix(ref Vector3 position)
        {
            if (shift != Vector3.zero)
            {
                position += new Vector3(shift.x, shift.y * View3D.Squash, shift.z);
            }
        }
    }

    [HarmonyPatch(typeof(SectionLayer_IsoRimBodies), nameof(SectionLayer_IsoRimBodies.StandsIn))]
    internal static class StandsInWhileStaged
    {
        private static void Postfix(Thing t, ref bool __result)
        {
            if (standInId >= 0 && t.thingIDNumber == standInId)
            {
                __result = true;
            }
        }
    }
}
