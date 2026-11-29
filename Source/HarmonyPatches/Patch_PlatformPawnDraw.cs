using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

[ULS_PresentationPatch]
[HarmonyPatch(typeof(DynamicDrawManager), nameof(DynamicDrawManager.DrawDynamicThings))]
internal static class Patch_PlatformPawnDraw_Fill
{
    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(DynamicDrawManager), nameof(DynamicDrawManager.DrawDynamicThings)) == null ||
            AccessTools.Field(typeof(DynamicDrawManager), "map") == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_FillMissing", ULS_LogLocate.VanillaMember("DynamicDrawManager.DrawDynamicThings / map"));
            return false;
        }

        return true;
    }

    private static void Prefix(Map ___map)
    {
        ULS_PlatformPawnDraw.Fill(___map);
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(PawnRenderer), "GetBodyPos")]
internal static class Patch_PlatformPawnDraw_GetBodyPos
{
    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(PawnRenderer), "GetBodyPos") == null ||
            AccessTools.Field(typeof(PawnRenderer), "pawn") == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_GetBodyPosMissing", ULS_LogLocate.VanillaMember("PawnRenderer.GetBodyPos / pawn"));
            return false;
        }

        return true;
    }

    private static void Postfix(Pawn ___pawn, ref Vector3 __result)
    {
        if (ULS_PlatformPawnDraw.TryGet(___pawn, out ULS_PlatformPawnDraw.Entry entry))
        {
            __result.z -= entry.sink;
            __result += entry.Offset;
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(PawnRenderer), "ParallelGetPreRenderResults")]
internal static class Patch_PlatformPawnDraw_DisableCache
{
    public static bool Prepare()
    {
        MethodInfo method = AccessTools.Method(typeof(PawnRenderer), "ParallelGetPreRenderResults");
        if (method == null || AccessTools.Field(typeof(PawnRenderer), "pawn") == null ||
            !method.GetParameters().Any(parameter => parameter.Name == "disableCache"))
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_DisableCacheMissing", ULS_LogLocate.VanillaMember("PawnRenderer.ParallelGetPreRenderResults / pawn / disableCache"));
            return false;
        }

        return true;
    }

    private static void Prefix(Pawn ___pawn, ref bool disableCache)
    {
        if (ULS_PlatformPawnDraw.TryGet(___pawn, out _))
        {
            disableCache = true;
        }
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(PawnRenderTree), nameof(PawnRenderTree.Draw))]
internal static class Patch_PlatformPawnDraw_RenderTreeScope
{
    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(PawnRenderTree), nameof(PawnRenderTree.Draw)) == null ||
            AccessTools.Field(typeof(PawnRenderTree), "pawn") == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_RenderTreeScopeMissing", ULS_LogLocate.VanillaMember("PawnRenderTree.Draw / pawn"));
            return false;
        }

        return true;
    }

    private static void Prefix(Pawn ___pawn, PawnDrawParms parms)
    {
        ULS_PlatformPawnDraw.Push(___pawn, parms.Cache || parms.Portrait);
    }

    private static void Finalizer()
    {
        ULS_PlatformPawnDraw.Pop();
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(PawnRenderer), "DrawShadowInternal")]
internal static class Patch_PlatformPawnDraw_ShadowScope
{
    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(PawnRenderer), "DrawShadowInternal") == null ||
            AccessTools.Field(typeof(PawnRenderer), "pawn") == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_ShadowScopeMissing", ULS_LogLocate.VanillaMember("PawnRenderer.DrawShadowInternal / pawn"));
            return false;
        }

        return true;
    }

    private static void Prefix(Pawn ___pawn)
    {
        ULS_PlatformPawnDraw.Push(___pawn, noClip: false);
    }

    private static void Finalizer()
    {
        ULS_PlatformPawnDraw.Pop();
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(GenDraw), nameof(GenDraw.DrawMeshNowOrLater), new[]
{
    typeof(Mesh), typeof(Matrix4x4), typeof(Material), typeof(bool), typeof(MaterialPropertyBlock)
})]
internal static class Patch_PlatformPawnDraw_NodeMesh
{
    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(GenDraw), nameof(GenDraw.DrawMeshNowOrLater), new[]
            {
                typeof(Mesh), typeof(Matrix4x4), typeof(Material), typeof(bool), typeof(MaterialPropertyBlock)
            }) == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_NodeMeshMissing", ULS_LogLocate.VanillaMember("GenDraw.DrawMeshNowOrLater(Mesh, Matrix4x4, Material, bool, MaterialPropertyBlock)"));
            return false;
        }

        return true;
    }

    private static void Prefix(ref Mesh mesh, ref Matrix4x4 matrix, Material mat)
    {
        ULS_PlatformPawnDraw.RewriteViaGenDraw(ref mesh, ref matrix, mat);
    }
}

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAiming))]
internal static class Patch_PlatformPawnDraw_Equipment
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAiming)) == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_EquipmentMissing", ULS_LogLocate.VanillaMember("PawnRenderUtility.DrawEquipmentAiming"));
            return false;
        }

        return true;
    }

    private static bool Prefix()
    {
        return !Fallback.Missing || !Fallback.Suppresses(ULS_PlatformPawnDraw.WouldRewrite(applySink: false));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformPawnDrawTranspiler.Rewrite(instructions, generator, ULS_LogLocate.Vanilla, "PawnRenderUtility.DrawEquipmentAiming",
            new[] { typeof(Mesh), typeof(Matrix4x4), typeof(Material), typeof(int) }, Fallback, placement: false,
            applySink: false);
    }
}

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(PawnOverlayDrawer), "DoDrawCall")]
internal static class Patch_PlatformPawnDraw_Overlay
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(PawnOverlayDrawer), "DoDrawCall") == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_OverlayMissing", ULS_LogLocate.VanillaMember("PawnOverlayDrawer.DoDrawCall"));
            return false;
        }

        return true;
    }

    private static bool Prefix()
    {
        return !Fallback.Missing || !Fallback.Suppresses(ULS_PlatformPawnDraw.WouldRewrite(applySink: false));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformPawnDrawTranspiler.Rewrite(instructions, generator, ULS_LogLocate.Vanilla, "PawnOverlayDrawer.DoDrawCall",
            new[]
            {
                typeof(Mesh), typeof(Matrix4x4), typeof(Material), typeof(int), typeof(Camera), typeof(int),
                typeof(MaterialPropertyBlock)
            }, Fallback, placement: false, applySink: false);
    }
}

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(CompShield), "Draw")]
internal static class Patch_PlatformPawnDraw_Shield
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(CompShield), "Draw") == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_ShieldMissing", ULS_LogLocate.VanillaMember("CompShield.Draw"));
            return false;
        }

        return true;
    }

    private static bool Prefix()
    {
        return !Fallback.Missing || !Fallback.Suppresses(ULS_PlatformPawnDraw.WouldRewrite(applySink: true));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformPawnDrawTranspiler.Rewrite(instructions, generator, ULS_LogLocate.Vanilla, "CompShield.Draw",
            new[] { typeof(Mesh), typeof(Matrix4x4), typeof(Material), typeof(int) }, Fallback, placement: false,
            applySink: true);
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(CompShield), nameof(CompShield.PostDraw))]
internal static class Patch_PlatformPawnDraw_BuiltInShieldScope
{
    public static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(CompShield), nameof(CompShield.PostDraw), Type.EmptyTypes) == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_BuiltInShieldScopeMissing", ULS_LogLocate.VanillaMember("CompShield.PostDraw"));
            return false;
        }

        return true;
    }

    private static void Prefix(CompShield __instance)
    {
        ULS_PlatformPawnDraw.Push(__instance.parent as Pawn, noClip: false);
    }

    private static void Finalizer()
    {
        ULS_PlatformPawnDraw.Pop();
    }
}

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(Graphic_Shadow), nameof(Graphic_Shadow.DrawWorker))]
internal static class Patch_PlatformPawnDraw_ContactShadow
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    private static AccessTools.FieldRef<Graphic_Shadow, ShadowData> shadowInfoRef;

    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(Graphic_Shadow), nameof(Graphic_Shadow.DrawWorker)) == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_ContactShadowClipMissing", ULS_LogLocate.VanillaMember("Graphic_Shadow.DrawWorker"));
            return false;
        }

        if (AccessTools.Field(typeof(Graphic_Shadow), "shadowInfo") == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_ContactShadowSplitMissing", ULS_LogLocate.VanillaMember("Graphic_Shadow.shadowInfo"));
        }
        else
        {
            shadowInfoRef = AccessTools.FieldRefAccess<Graphic_Shadow, ShadowData>("shadowInfo");
        }

        return true;
    }

    private static bool Prefix(Graphic_Shadow __instance, Vector3 loc, Thing thing)
    {
        if (shadowInfoRef != null && ULS_PlatformPawnDraw.TryDrawContactShadow(thing, shadowInfoRef(__instance), loc))
        {
            return false;
        }

        return !Fallback.Missing || !Fallback.Suppresses(ULS_PlatformPawnDraw.WouldRewrite(applySink: true));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformPawnDrawTranspiler.Rewrite(instructions, generator, ULS_LogLocate.Vanilla, "Graphic_Shadow.DrawWorker",
            new[] { typeof(Mesh), typeof(Vector3), typeof(Quaternion), typeof(Material), typeof(int) }, Fallback,
            placement: true, applySink: true);
    }
}

[ULS_PresentationPatch]
[HarmonyPatch(typeof(Pawn_StanceTracker), nameof(Pawn_StanceTracker.StanceTrackerDraw))]
internal static class Patch_PlatformPawnDraw_StanceScope
{
    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(Pawn_StanceTracker), nameof(Pawn_StanceTracker.StanceTrackerDraw)) == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_StanceScopeMissing", ULS_LogLocate.VanillaMember("Pawn_StanceTracker.StanceTrackerDraw"));
            return false;
        }

        return true;
    }

    private static void Prefix(Pawn_StanceTracker __instance)
    {
        ULS_PlatformPawnDraw.Push(__instance.pawn, noClip: false);
    }

    private static void Finalizer()
    {
        ULS_PlatformPawnDraw.Pop();
    }
}

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(GenDraw), nameof(GenDraw.DrawAimPieRaw))]
internal static class Patch_PlatformPawnDraw_AimPie
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(GenDraw), nameof(GenDraw.DrawAimPieRaw)) == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_AimPieMissing", ULS_LogLocate.VanillaMember("GenDraw.DrawAimPieRaw"));
            return false;
        }

        return true;
    }

    private static bool Prefix()
    {
        return !Fallback.Missing || !Fallback.Suppresses(ULS_PlatformPawnDraw.WouldRewrite(applySink: true));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformPawnDrawTranspiler.Rewrite(instructions, generator, ULS_LogLocate.Vanilla, "GenDraw.DrawAimPieRaw",
            new[] { typeof(Mesh), typeof(Vector3), typeof(Quaternion), typeof(Material), typeof(int) }, Fallback,
            placement: true, applySink: true, bakeSunCast: false);
    }
}

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(GenDraw), nameof(GenDraw.DrawCooldownCircle))]
internal static class Patch_PlatformPawnDraw_CooldownCircle
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(GenDraw), nameof(GenDraw.DrawCooldownCircle)) == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_CooldownCircleMissing", ULS_LogLocate.VanillaMember("GenDraw.DrawCooldownCircle"));
            return false;
        }

        return true;
    }

    private static bool Prefix()
    {
        return !Fallback.Missing || !Fallback.Suppresses(ULS_PlatformPawnDraw.WouldRewrite(applySink: true));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformPawnDrawTranspiler.Rewrite(instructions, generator, ULS_LogLocate.Vanilla, "GenDraw.DrawCooldownCircle",
            new[] { typeof(Mesh), typeof(Matrix4x4), typeof(Material), typeof(int) }, Fallback, placement: false,
            applySink: true);
    }
}

[ULS_PresentationPatch(nameof(Fallback))]
[HarmonyPatch(typeof(PawnHeadOverlays), nameof(PawnHeadOverlays.RenderStatusOverlays))]
internal static class Patch_PlatformPawnDraw_HeadHalo
{
    internal static readonly ULS_PresentationFallback Fallback = new ULS_PresentationFallback();

    public static bool Prepare()
    {
        if (AccessTools.Method(typeof(PawnHeadOverlays), nameof(PawnHeadOverlays.RenderStatusOverlays)) == null)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_HeadHaloMissing", ULS_LogLocate.VanillaMember("PawnHeadOverlays.RenderStatusOverlays"));
            return false;
        }

        return true;
    }

    private static bool Prefix()
    {
        return !Fallback.Missing || !Fallback.Suppresses(ULS_PlatformPawnDraw.WouldRewrite(applySink: true));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = instructions.ToList();
        MethodInfo drawWorker = AccessTools.Method(typeof(Graphic), nameof(Graphic.DrawWorker));
        List<int> sites = new List<int>();
        for (int i = 0; i < codes.Count; i++)
        {
            if (codes[i].Calls(drawWorker))
            {
                sites.Add(i);
            }
        }

        if (sites.Count != 1)
        {
            Fallback.MarkMissing();
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDraw_HeadHaloDrawWorkerSites", ULS_LogLocate.VanillaSite("PawnHeadOverlays.RenderStatusOverlays", ULS_LogText.Fragment("ULS_Log_Frag_PlatformPawnDraw_HeadHaloDrawWorkerSite")));
            return codes;
        }

        codes[sites[0]].opcode = OpCodes.Call;
        codes[sites[0]].operand = AccessTools.Method(typeof(Patch_PlatformPawnDraw_HeadHalo), nameof(DrawUnlessRewritten));
        return codes;
    }

    private static void DrawUnlessRewritten(Graphic graphic, Vector3 loc, Rot4 rot, ThingDef thingDef, Thing thing,
        float extraRotation)
    {
        if (!ULS_PlatformPawnDraw.WouldRewrite(applySink: true))
        {
            graphic.DrawWorker(loc, rot, thingDef, thing, extraRotation);
        }
    }
}
