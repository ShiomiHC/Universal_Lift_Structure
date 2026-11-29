using System.Reflection.Emit;

namespace Universal_Lift_Structure;

internal static class ULS_PlatformContentDrawPatches
{
    internal static readonly Type[] PlacementParams =
        { typeof(Mesh), typeof(Vector3), typeof(Quaternion), typeof(Material), typeof(int) };

    internal static readonly Type[] PlacementBlockParams =
    {
        typeof(Mesh), typeof(Vector3), typeof(Quaternion), typeof(Material), typeof(int), typeof(Camera),
        typeof(int), typeof(MaterialPropertyBlock)
    };

    internal static readonly Type[] PlacementCameraParams =
    {
        typeof(Mesh), typeof(Vector3), typeof(Quaternion), typeof(Material), typeof(int), typeof(Camera), typeof(int)
    };

    internal static readonly Type[] MatrixBlockParams =
    {
        typeof(Mesh), typeof(Matrix4x4), typeof(Material), typeof(int), typeof(Camera), typeof(int),
        typeof(MaterialPropertyBlock)
    };

    internal static readonly Type[] MatrixParams = { typeof(Mesh), typeof(Matrix4x4), typeof(Material), typeof(int) };

    internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator, string targetName, Type[] drawMeshParams, bool placement)
    {
        return ULS_PlatformPawnDrawTranspiler.Rewrite(instructions, generator, ULS_LogLocate.Vanilla, targetName, drawMeshParams,
            ULS_PlatformContentDraw.DynamicRewrite, placement, applySink: false, bakeSunCast: false);
    }

    internal static bool Gate()
    {
        return !ULS_PlatformContentDraw.DynamicRewrite.Missing ||
               !ULS_PlatformContentDraw.DynamicRewrite.Suppresses(ULS_PlatformPawnDraw.WouldRewrite(applySink: false));
    }
}

[ULS_PresentationPatch(typeof(ULS_PlatformContentDraw), nameof(ULS_PlatformContentDraw.DynamicRewrite))]
[HarmonyPatch(typeof(Graphic), "DrawMeshInt")]
internal static class Patch_PlatformContentDraw_GraphicMesh
{
    public static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(Graphic), "DrawMeshInt") != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformContentDraw_PatchMissing",
            ULS_LogLocate.VanillaMember(typeof(Graphic).Name + ".DrawMeshInt"));
        ULS_PlatformContentDraw.DynamicRewrite.MarkMissing();
        return false;
    }

    private static bool Prefix()
    {
        return ULS_PlatformContentDrawPatches.Gate();
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformContentDrawPatches.Rewrite(instructions, generator, "Graphic.DrawMeshInt",
            ULS_PlatformContentDrawPatches.PlacementParams, placement: true);
    }
}

[ULS_PresentationPatch(typeof(ULS_PlatformContentDraw), nameof(ULS_PlatformContentDraw.DynamicRewrite))]
[HarmonyPatch(typeof(Graphic_Multi_AgeSecs), "DrawMeshInt")]
internal static class Patch_PlatformContentDraw_AgeSecsMesh
{
    public static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(Graphic_Multi_AgeSecs), "DrawMeshInt") != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformContentDraw_PatchMissing",
            ULS_LogLocate.VanillaMember(typeof(Graphic_Multi_AgeSecs).Name + ".DrawMeshInt"));
        ULS_PlatformContentDraw.DynamicRewrite.MarkMissing();
        return false;
    }

    private static bool Prefix()
    {
        return ULS_PlatformContentDrawPatches.Gate();
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformContentDrawPatches.Rewrite(instructions, generator, "Graphic_Multi_AgeSecs.DrawMeshInt",
            ULS_PlatformContentDrawPatches.PlacementBlockParams, placement: true);
    }
}

[ULS_PresentationPatch(typeof(ULS_PlatformContentDraw), nameof(ULS_PlatformContentDraw.DynamicRewrite))]
[HarmonyPatch(typeof(Graphic_Multi_Mote), "DrawMeshInt")]
internal static class Patch_PlatformContentDraw_MoteMesh
{
    public static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(Graphic_Multi_Mote), "DrawMeshInt") != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformContentDraw_PatchMissing",
            ULS_LogLocate.VanillaMember(typeof(Graphic_Multi_Mote).Name + ".DrawMeshInt"));
        ULS_PlatformContentDraw.DynamicRewrite.MarkMissing();
        return false;
    }

    private static bool Prefix()
    {
        return ULS_PlatformContentDrawPatches.Gate();
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformContentDrawPatches.Rewrite(instructions, generator, "Graphic_Multi_Mote.DrawMeshInt",
            ULS_PlatformContentDrawPatches.PlacementBlockParams, placement: true);
    }
}

[ULS_PresentationPatch(typeof(ULS_PlatformContentDraw), nameof(ULS_PlatformContentDraw.DynamicRewrite))]
[HarmonyPatch(typeof(Graphic_WithPropertyBlock), "DrawMeshInt")]
internal static class Patch_PlatformContentDraw_PropertyBlockMesh
{
    public static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(Graphic_WithPropertyBlock), "DrawMeshInt") != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformContentDraw_PatchMissing",
            ULS_LogLocate.VanillaMember(typeof(Graphic_WithPropertyBlock).Name + ".DrawMeshInt"));
        ULS_PlatformContentDraw.DynamicRewrite.MarkMissing();
        return false;
    }

    private static bool Prefix()
    {
        return ULS_PlatformContentDrawPatches.Gate();
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformContentDrawPatches.Rewrite(instructions, generator, "Graphic_WithPropertyBlock.DrawMeshInt",
            ULS_PlatformContentDrawPatches.MatrixBlockParams, placement: false);
    }
}

[ULS_PresentationPatch(typeof(ULS_PlatformContentDraw), nameof(ULS_PlatformContentDraw.DynamicRewrite))]
[HarmonyPatch(typeof(Graphic_WithPropertyBlockRandom), "DrawMeshInt")]
internal static class Patch_PlatformContentDraw_PropertyBlockRandomMesh
{
    public static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(Graphic_WithPropertyBlockRandom), "DrawMeshInt") != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformContentDraw_PatchMissing",
            ULS_LogLocate.VanillaMember(typeof(Graphic_WithPropertyBlockRandom).Name + ".DrawMeshInt"));
        ULS_PlatformContentDraw.DynamicRewrite.MarkMissing();
        return false;
    }

    private static bool Prefix()
    {
        return ULS_PlatformContentDrawPatches.Gate();
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformContentDrawPatches.Rewrite(instructions, generator,
            "Graphic_WithPropertyBlockRandom.DrawMeshInt", ULS_PlatformContentDrawPatches.MatrixBlockParams,
            placement: false);
    }
}

[ULS_PresentationPatch(typeof(ULS_PlatformContentDraw), nameof(ULS_PlatformContentDraw.DynamicRewrite))]
[HarmonyPatch(typeof(Graphic_Flicker), nameof(Graphic_Flicker.DrawWorker))]
internal static class Patch_PlatformContentDraw_Flicker
{
    public static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(Graphic_Flicker), nameof(Graphic_Flicker.DrawWorker)) != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformContentDraw_PatchMissing",
            ULS_LogLocate.VanillaMember(typeof(Graphic_Flicker).Name + "." + nameof(Graphic_Flicker.DrawWorker)));
        ULS_PlatformContentDraw.DynamicRewrite.MarkMissing();
        return false;
    }

    private static bool Prefix()
    {
        return ULS_PlatformContentDrawPatches.Gate();
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformContentDrawPatches.Rewrite(instructions, generator, "Graphic_Flicker.DrawWorker",
            ULS_PlatformContentDrawPatches.MatrixParams, placement: false);
    }
}

[ULS_PresentationPatch(typeof(ULS_PlatformContentDraw), nameof(ULS_PlatformContentDraw.DynamicRewrite))]
[HarmonyPatch(typeof(Graphic_RandomRotated), nameof(Graphic_RandomRotated.DrawWorker))]
internal static class Patch_PlatformContentDraw_RandomRotated
{
    public static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(Graphic_RandomRotated), nameof(Graphic_RandomRotated.DrawWorker)) != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformContentDraw_PatchMissing",
            ULS_LogLocate.VanillaMember(typeof(Graphic_RandomRotated).Name + "." + nameof(Graphic_RandomRotated.DrawWorker)));
        ULS_PlatformContentDraw.DynamicRewrite.MarkMissing();
        return false;
    }

    private static bool Prefix()
    {
        return ULS_PlatformContentDrawPatches.Gate();
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        return ULS_PlatformContentDrawPatches.Rewrite(instructions, generator, "Graphic_RandomRotated.DrawWorker",
            ULS_PlatformContentDrawPatches.PlacementCameraParams, placement: true);
    }
}
