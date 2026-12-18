using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

internal static class ULS_PlatformPawnDrawTranspiler
{
    internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator, ULS_LogText.Part source, string targetName, Type[] drawMeshParams,
        bool placement, bool applySink, bool bakeSunCast = true, bool allMatches = false, bool unredirected = false,
        ULS_PresentationFallback fallback = null)
    {
        if (unredirected && (!placement || bakeSunCast))
        {
            throw new ArgumentException(
                ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_PlatformPawnDrawTranspiler_UnredirectedNeedsPlacement"), nameof(unredirected));
        }

        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        List<int> callIndices = FindDrawMesh(codes, drawMeshParams);
        if (callIndices.Count == 0 || !allMatches && callIndices.Count > 1)
        {
            fallback?.Record(targetName, injected: false);
            ULS_LogText.Report("ULS_Log_Warning_Visual_PlatformPawnDrawTranspiler_MissingInjectionPoint",
                ULS_LogLocate.Site(source, targetName, ULS_LogText.Fragment("ULS_Log_Frag_PlatformPawnDrawTranspiler_DrawMeshSite",
                    string.Join(", ", drawMeshParams.Select(type => type.Name)))));
            return codes;
        }

        int count = drawMeshParams.Length;
        LocalBuilder[] locals = new LocalBuilder[count];
        for (int i = 0; i < count; i++)
        {
            locals[i] = generator.DeclareLocal(drawMeshParams[i]);
        }

        for (int site = callIndices.Count - 1; site >= 0; site--)
        {
            InsertRewrite(codes, callIndices[site], locals, placement, applySink, RewriteMethod(placement, bakeSunCast, unredirected));
        }

        fallback?.Record(targetName, injected: true);
        return codes;
    }

    private static void InsertRewrite(List<CodeInstruction> codes, int callIndex, LocalBuilder[] locals,
        bool placement, bool applySink, MethodInfo rewriteMethod)
    {
        int count = locals.Length;
        List<CodeInstruction> insert = new List<CodeInstruction>(count * 3 + 4);
        for (int i = count - 1; i >= 0; i--)
        {
            insert.Add(new CodeInstruction(OpCodes.Stloc_S, locals[i]));
        }

        insert.Add(new CodeInstruction(OpCodes.Ldloca_S, locals[0]));
        insert.Add(new CodeInstruction(OpCodes.Ldloca_S, locals[1]));
        if (placement)
        {
            insert.Add(new CodeInstruction(OpCodes.Ldloca_S, locals[2]));
        }

        insert.Add(new CodeInstruction(OpCodes.Ldloc_S, locals[placement ? 3 : 2]));
        insert.Add(new CodeInstruction(OpCodes.Ldc_I4, applySink ? 1 : 0));
        insert.Add(new CodeInstruction(OpCodes.Call, rewriteMethod));
        for (int i = 0; i < count; i++)
        {
            insert.Add(new CodeInstruction(OpCodes.Ldloc_S, locals[i]));
        }

        CodeInstruction original = codes[callIndex];
        insert.Add(original.Clone());
        insert.Add(CodeInstruction.Call(typeof(ULS_PlatformPawnDraw), nameof(ULS_PlatformPawnDraw.EndSubmission)));
        insert[0].labels.AddRange(original.labels);
        insert[0].blocks.AddRange(original.blocks);
        codes.RemoveAt(callIndex);
        codes.InsertRange(callIndex, insert);
    }

    private static List<int> FindDrawMesh(List<CodeInstruction> codes, Type[] drawMeshParams)
    {
        List<int> found = new List<int>();
        for (int i = 0; i < codes.Count; i++)
        {
            if (codes[i].operand is not MethodInfo method || method.DeclaringType != typeof(Graphics) ||
                method.Name != nameof(Graphics.DrawMesh))
            {
                continue;
            }

            if (!Matches(method.GetParameters(), drawMeshParams))
            {
                continue;
            }

            found.Add(i);
        }

        return found;
    }

    private static bool Matches(ParameterInfo[] parameters, Type[] types)
    {
        if (parameters.Length != types.Length)
        {
            return false;
        }

        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].ParameterType != types[i])
            {
                return false;
            }
        }

        return true;
    }

    private static MethodInfo RewriteMethod(bool placement, bool bakeSunCast, bool unredirected)
    {
        if (unredirected)
        {
            return AccessTools.Method(typeof(ULS_PlatformPawnDraw), nameof(ULS_PlatformPawnDraw.RewritePlacementUnredirected));
        }

        return placement
            ? AccessTools.Method(typeof(ULS_PlatformPawnDraw), bakeSunCast
                ? nameof(ULS_PlatformPawnDraw.RewritePlacement)
                : nameof(ULS_PlatformPawnDraw.RewritePlacementUnbaked))
            : AccessTools.Method(typeof(ULS_PlatformPawnDraw), nameof(ULS_PlatformPawnDraw.Rewrite),
                new[] { typeof(Mesh).MakeByRefType(), typeof(Matrix4x4).MakeByRefType(), typeof(Material), typeof(bool) });
    }
}
