using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using WShader = Waylith.Rendering.Shader;

namespace Universal_Lift_Structure;

internal static class ULS_InstancedShaders
{
    private const string TwinPrefix = "ULS_Inst_";
    private const string DefaultVertexFile = "SceneDefault.vert.glsl";
    private const string InstancedVertexFile = "Transparent.vert.glsl";
    private const string GeneratedFolderName = "ULS_GeneratedShaders";
    private const string InstanceSlot = "_InstanceTransforms";

    private const string InstanceBlock =
        "\n#ifdef INSTANCED\nlayout(std430, set = 2, binding = 2) readonly buffer _InstanceTransforms\n{\n    mat4 instanceTransforms[];\n};\n#endif\n";

    private static readonly Regex LayoutQualifier = new Regex(@"layout\s*\(([^)]*)\)");
    private static readonly Regex SetTwo = new Regex(@"\bset\s*=\s*2\b");
    private static readonly Regex BindingNumber = new Regex(@"\bbinding\s*=\s*(\d+)");

    private readonly record struct Twin(bool self, Shader shader);

    private static readonly Dictionary<WShader, Twin> shaderTwins = new Dictionary<WShader, Twin>();

    private static readonly Dictionary<Material, Material> materialTwins = new Dictionary<Material, Material>();

    private static readonly Dictionary<Material, Material> twinSources = new Dictionary<Material, Material>();

    internal static bool MaterialsEmpty => materialTwins.Count == 0 && twinSources.Count == 0;

    internal static Material MaterialFor(Material source)
    {
        if (materialTwins.TryGetValue(source, out Material cached))
        {
            return cached;
        }

        Twin twin = TwinOf(source.engineMaterial.Shader);
        Material result = null;
        if (twin.self)
        {
            result = source;
        }
        else if (twin.shader != null)
        {
            result = new Material(source);
            result.shader = twin.shader;
            twinSources.Add(result, source);
        }

        materialTwins.Add(source, result);
        return result;
    }

    internal static void ClearMaterials()
    {
        foreach (Material twin in twinSources.Keys)
        {
            UnityEngine.Object.Destroy(twin);
        }

        twinSources.Clear();
        materialTwins.Clear();
    }

    private static Twin TwinOf(WShader engine)
    {
        if (!shaderTwins.TryGetValue(engine, out Twin twin))
        {
            twin = Build(engine);
            shaderTwins.Add(engine, twin);
        }

        return twin;
    }

    private static Twin Build(WShader engine)
    {
        try
        {
            string vertex = Waylith.Rendering.ShaderSourceLoader.ReadShaderSource(engine.VertexShaderFileName);
            bool vertexInstanced = vertex.Contains("INSTANCED", StringComparison.Ordinal) ||
                                   vertex.Contains("gl_InstanceIndex", StringComparison.Ordinal);
            if (vertexInstanced && HasInstanceSlot(engine))
            {
                return new Twin(true, null);
            }

            if (engine.VertexShaderFileName != DefaultVertexFile)
            {
                return default;
            }

            var definition = new Waylith.Rendering.ShaderProgramDefinition();
            foreach (FieldInfo field in typeof(Waylith.Rendering.ShaderProgramDefinition).GetFields(
                         BindingFlags.Public | BindingFlags.Instance))
            {
                field.SetValue(definition, field.GetValue(engine.Program));
            }

            definition.vertexShaderFileName = InstancedVertexFile;
            definition.fragmentShaderFileName = WriteFragment(engine.FragmentShaderFileName);
            string key = TwinPrefix + engine.Key;
            var shader = new WShader(key, key, definition, engine.Keywords.ToArray(), null, engine.PipelineState,
                engine.IconShaderKey);
            if (shader.ConfigErrors().Any())
            {
                return default;
            }

            if (!HasInstanceSlot(shader))
            {
                ULS_LogText.Report("ULS_Log_Warning_Visual_InstancedShaders_TwinNoInstanceSlot", engine.Key);
                return default;
            }

            Waylith.Rendering.ShaderRegistry.Register(shader);
            return new Twin(false, Shader.FromEngineShader(key, shader));
        }
        catch (IOException e)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_InstancedShaders_TwinIoFailed", engine.Key, e.Message);
            return default;
        }
        catch (UnauthorizedAccessException e)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_InstancedShaders_TwinIoFailed", engine.Key, e.Message);
            return default;
        }
    }

    private static bool HasInstanceSlot(WShader shader)
    {
        foreach (var slot in shader.MaterialLayout.StorageBufferSlots)
        {
            if (slot.PropertyName == InstanceSlot)
            {
                return true;
            }
        }

        return false;
    }

    private static string WriteFragment(string fragmentFile)
    {
        string source = Waylith.Rendering.ShaderSourceLoader.ReadShaderSource(fragmentFile);
        string shifted = LayoutQualifier.Replace(source, layout =>
        {
            string inner = layout.Groups[1].Value;
            if (!SetTwo.IsMatch(inner))
            {
                return layout.Value;
            }

            return "layout(" + BindingNumber.Replace(inner, binding =>
            {
                int n = int.Parse(binding.Groups[1].Value);
                return n < 2 ? binding.Value : "binding = " + (n + 1);
            }) + ")";
        });
        int eol = shifted.IndexOf('\n');
        string text = shifted.StartsWith("#version", StringComparison.Ordinal) && eol >= 0
            ? shifted.Substring(0, eol + 1) + InstanceBlock + shifted.Substring(eol + 1)
            : InstanceBlock + shifted;

        string folder = Path.Combine(GenFilePaths.SaveDataFolderPath, GeneratedFolderName);
        Directory.CreateDirectory(folder);
        string name = TwinPrefix + fragmentFile;
        string path = Path.Combine(folder, name);
        if (!File.Exists(path) || File.ReadAllText(path) != text)
        {
            File.WriteAllText(path, text);
        }

        Waylith.Rendering.ShaderSourceLoader.RegisterShaderSourceDirectory(folder);
        return name;
    }
}
