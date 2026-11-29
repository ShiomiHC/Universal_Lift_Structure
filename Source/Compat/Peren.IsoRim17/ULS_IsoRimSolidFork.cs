using System;
using System.IO;
using Verse;
using Waylith.Rendering;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimSolidFork : Mod
{
    private const string OriginalFile = "IsoRimSolid.frag.glsl";
    private const string ForkFile = "ULS_IsoRimSolid.frag.glsl";
    private const string GeneratedFolderName = "ULS_GeneratedShaders";

    private const string OriginalCondition = "abs(faceNormal.y) < 0.92 && p.y < 0.002";
    private const string ForkCondition = "abs(faceNormal.y) < 0.92 && abs(p.y) < 0.002";

    public ULS_IsoRimSolidFork(ModContentPack content) : base(content)
    {
        string originalPath = ShaderSourceLoader.ResolveShaderPath(OriginalFile);
        string generated = Generate(File.ReadAllText(originalPath), out int matches);
        if (matches != 1)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_IsoRim_SolidForkConditionCount",
                ULS_LogLocate.Site(ULS_IsoRimLocate.Source, originalPath,
                    ULS_LogText.Fragment("ULS_Log_Frag_IsoRim_SolidForkConditionSite", OriginalCondition)));
        }

        string folder = Path.Combine(GenFilePaths.SaveDataFolderPath, GeneratedFolderName);
        Directory.CreateDirectory(folder);
        string forkPath = Path.Combine(folder, ForkFile);
        if (!File.Exists(forkPath) || File.ReadAllText(forkPath) != generated)
        {
            File.WriteAllText(forkPath, generated);
        }

        ShaderSourceLoader.RegisterShaderSourceDirectory(folder);
    }

    private static string Generate(string original, out int matches)
    {
        matches = 0;
        for (int at = original.IndexOf(OriginalCondition, StringComparison.Ordinal);
             at >= 0;
             at = original.IndexOf(OriginalCondition, at + OriginalCondition.Length, StringComparison.Ordinal))
        {
            matches++;
        }

        return matches == 1 ? original.Replace(OriginalCondition, ForkCondition, StringComparison.Ordinal) : original;
    }
}
