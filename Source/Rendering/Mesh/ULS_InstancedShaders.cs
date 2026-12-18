using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using W = Waylith.Rendering;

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

    internal const string ClipSlot = "_ULS_ClipLines";
    private static readonly Regex Main = new(@"\bvoid\s+main\s*\(\s*(?:void\s*)?\)");

    private sealed class Twin
    {
        internal bool self, instanced, pieces, warned;
        internal W.Shader engine;
        internal Shader shader, fallback;
        internal object failure;
        internal Task<string> warm;
        internal readonly Dictionary<string, string> variants = new();
    }

    private sealed class Copy
    {
        internal int version;
        internal Twin twin;
        internal Material material;
        internal bool valid;
    }

    private static readonly Dictionary<W.Shader, Twin> shaderTwins = new();

    private static readonly Dictionary<Material, Copy> materialTwins = new();

    private static readonly Dictionary<Material, Material> twinSources = new();

    internal static bool MaterialsEmpty => materialTwins.Count == 0 && twinSources.Count == 0;

    internal static bool UsesClipBuffer(Material material) =>
        twinSources.TryGetValue(material, out Material source) && materialTwins[source].valid;

    internal static void ClearMaterials()
    {
        foreach (Material twin in twinSources.Keys)
        {
            UnityEngine.Object.Destroy(twin);
        }

        twinSources.Clear();
        materialTwins.Clear();
    }

    internal enum Fetch { Single, Instances, Pieces }

    internal static Material ClipMaterial(Material source, Fetch fetch, bool immediate = false,
        Material companion = null, bool bake = false)
    {
        if (source == null || immediate || source.passCount != 1 || ULS_MeshDraw.printInto != null ||
            ULS_DrawCompatHooks.View3DActive?.Invoke() == true ||
            fetch == Fetch.Instances && (companion != null || bake))
        {
            return null;
        }

        Copy copy = Sync(source);
        if (!copy.valid || fetch == Fetch.Pieces && !copy.twin.pieces ||
            fetch == Fetch.Instances && !copy.twin.instanced)
        {
            return null;
        }

        return copy.material;
    }

    internal static Material MaterialFor(Material source)
    {
        Copy copy = Sync(source);
        if (copy.valid && copy.twin.instanced)
        {
            return copy.material;
        }

        if (copy.twin.self)
        {
            return source;
        }

        return !copy.valid && copy.twin.fallback != null ? copy.material : null;
    }

    private static Copy Sync(Material source)
    {
        var material = source.engineMaterial;
        if (!materialTwins.TryGetValue(source, out Copy copy))
        {
            copy = new Copy();
            materialTwins.Add(source, copy);
        }
        else if (copy.version == material.Version)
        {
            return copy;
        }

        W.Shader engine = material.Shader;
        Twin twin = Get(engine);
        copy.twin = twin;
        copy.version = material.Version;
        object error = twin.failure;
        if (twin.engine != null)
        {
            string key = material.KeywordKey ?? string.Empty;
            if (!twin.variants.TryGetValue(key, out string compileError))
            {
                compileError = key.Length == 0 && twin.warm is { IsCompletedSuccessfully: true }
                    ? twin.warm.Result : Compile(twin.engine, key);
                twin.variants.Add(key, compileError);
            }

            error = compileError;
            if (error == null && twin.shader == null)
            {
                twin.shader = Register(twin.engine);
            }
        }

        copy.valid = error == null && twin.shader != null;
        if (copy.valid)
        {
            Update(source, copy, twin.shader);
        }
        else
        {
            if (error != null && !twin.warned)
            {
                twin.warned = true;
                ULS_LogText.Report("ULS_Log_Warning_Visual_InstancedShaders_ClipFailed", engine.Key, error);
            }

            if (!twin.self && engine.VertexShaderFileName == DefaultVertexFile && engine.PrecompiledStages == null)
            {
                twin.fallback ??= BuildFallback(engine);
                if (twin.fallback != null)
                {
                    Update(source, copy, twin.fallback);
                }
            }
        }

        return copy;
    }

    private static void Update(Material source, Copy copy, Shader shader)
    {
        if (copy.material == null)
        {
            copy.material = new Material(shader);
            twinSources.Add(copy.material, source);
        }

        Material target = copy.material;
        target.shader = shader;
        target.CopyPropertiesFromMaterial(source);
        target.renderQueue = source.renderQueue;
        target.shaderKeywords = source.shaderKeywords;
    }

    private static Shader Register(W.Shader shader)
    {
        W.ShaderRegistry.Register(shader);
        return Shader.FromEngineShader(shader.Key, shader);
    }

    internal static void WarmUp()
    {
        var names = new HashSet<string> { "Cutout" };
        void Add(ShaderTypeDef type)
        {
            if (type?.shaderPath is { Length: > 0 } path)
            {
                names.Add(Path.GetFileName(path));
            }
        }

        void Visit(PawnRenderNodeProperties node)
        {
            Add(node?.shaderTypeDef);
            if (node?.children != null)
            {
                foreach (var child in node.children)
                {
                    Visit(child);
                }
            }
        }

        foreach (var def in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            Add(def.graphicData?.shaderType);
            if (def.race?.renderTree != null)
            {
                Visit(def.race.renderTree.root);
            }
        }

        foreach (var tree in DefDatabase<PawnRenderTreeDef>.AllDefsListForReading)
        {
            Visit(tree.root);
        }

        foreach (string name in names)
        {
            if (!W.ShaderRegistry.TryResolve(name, out var engine))
            {
                continue;
            }

            Twin twin = Get(engine);
            if (twin.engine is not { } program || twin.warm != null)
            {
                continue;
            }

            twin.warm = Task.Run(() => Compile(program, string.Empty));
        }
    }

    private static Twin Get(W.Shader engine)
    {
        if (shaderTwins.TryGetValue(engine, out Twin twin))
        {
            return twin;
        }

        twin = new Twin();
        shaderTwins.Add(engine, twin);
        if (engine.PrecompiledStages != null)
        {
            return twin;
        }

        try
        {
            string vertex = W.ShaderSourceLoader.ReadShaderSource(engine.VertexShaderFileName);
            twin.self = (vertex.Contains("INSTANCED") || vertex.Contains("gl_InstanceIndex")) && Has(engine, InstanceSlot);
            if (engine.Program.passShaderOverrides?.Count > 0 ||
                engine.MaterialLayout.StorageBufferSlots.Any(slot => slot.PropertyName != InstanceSlot))
            {
                return twin;
            }

            string fragment = W.ShaderSourceLoader.ReadShaderSource(engine.FragmentShaderFileName);
            if (Regex.IsMatch(vertex + "\n" + fragment, @"\bbuffer\s+(?!_InstanceTransforms\b)\w+\s*\{"))
            {
                return twin;
            }

            W.Shader shader;
            if (engine.VertexShaderFileName == DefaultVertexFile)
            {
                string instanced = W.ShaderSourceLoader.ReadShaderSource(InstancedVertexFile);
                shader = CreateClip(engine, twin, instanced, Shift(fragment), true, TwinPrefix);

                if (shader is { HasErrors: true } && shader.ConfigErrors().Any())
                {
                    shader = CreateClip(engine, twin, vertex, fragment, false, "ULS_Clip_");
                }
            }
            else
            {
                shader = CreateClip(engine, twin, vertex, fragment, twin.self, TwinPrefix);
            }

            if (shader == null)
            {
                twin.failure = ULS_LogText.Fragment("ULS_Log_Frag_InstancedShaders_NoSingleMain");
                return twin;
            }

            if (shader.HasErrors || !Has(shader, ClipSlot) || twin.instanced && !Has(shader, InstanceSlot))
            {
                twin.failure = string.Join("; ", shader.ConfigErrors()) + " [" + ClipSlot + "]";
                return twin;
            }

            twin.engine = shader;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            twin.failure = e.Message;
        }

        return twin;
    }

    private static W.Shader CreateClip(W.Shader engine, Twin twin, string vertex, string fragment, bool instanced, string prefix)
    {
        if (Main.Matches(vertex).Count != 1 || Main.Matches(fragment).Count != 1)
        {
            return null;
        }

        twin.instanced = instanced;
        twin.pieces = !Regex.IsMatch(vertex, @"@vertex\s+TexCoord1\b");
        (vertex, fragment) = Wrap(vertex, fragment, twin.pieces);
        return Create(engine, vertex, fragment, prefix);
    }

    private static bool Has(W.Shader engine, string name) =>
        engine.MaterialLayout.StorageBufferSlots.Any(slot => slot.PropertyName == name);

    private static Shader BuildFallback(W.Shader engine)
    {
        try
        {
            var shader = Create(engine, W.ShaderSourceLoader.ReadShaderSource(InstancedVertexFile),
                Shift(W.ShaderSourceLoader.ReadShaderSource(engine.FragmentShaderFileName)), "ULS_Batch_");
            if (shader.HasErrors)
            {
                return null;
            }

            if (!Has(shader, InstanceSlot))
            {
                ULS_LogText.Report("ULS_Log_Warning_Visual_InstancedShaders_TwinNoInstanceSlot", engine.Key);
                return null;
            }

            return Compile(shader, string.Empty) == null ? Register(shader) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_InstancedShaders_TwinIoFailed", engine.Key, e.Message);
            return null;
        }
    }

    private static W.Shader Create(W.Shader engine, string vertex, string fragment, string prefix)
    {
        var definition = new W.ShaderProgramDefinition();
        foreach (FieldInfo field in typeof(W.ShaderProgramDefinition).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            field.SetValue(definition, field.GetValue(engine.Program));
        }

        string name = prefix + Path.GetFileName(engine.VertexShaderFileName) + "_" + Path.GetFileName(engine.FragmentShaderFileName);
        definition.vertexShaderFileName = Write(name + ".vert.glsl", vertex);
        definition.fragmentShaderFileName = Write(name + ".frag.glsl", fragment);
        string key = prefix + engine.Key;
        return new W.Shader(key, key, definition, engine.Keywords.ToArray(), null, engine.PipelineState, engine.IconShaderKey);
    }

    private static string Shift(string source)
    {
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
        return shifted.StartsWith("#version", StringComparison.Ordinal) && eol >= 0
            ? shifted.Substring(0, eol + 1) + InstanceBlock + shifted.Substring(eol + 1)
            : InstanceBlock + shifted;
    }

    private static string Write(string name, string text)
    {
        string folder = Path.Combine(GenFilePaths.SaveDataFolderPath, GeneratedFolderName);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        if (!File.Exists(path) || File.ReadAllText(path) != text)
        {
            File.WriteAllText(path, text);
        }

        W.ShaderSourceLoader.RegisterShaderSourceDirectory(folder);
        return name;
    }

    private static (string, string) Wrap(string vertex, string fragment, bool pieces)
    {
        string both = vertex + "\n" + fragment;
        int binding = 0, location = 0;
        foreach (Match layout in LayoutQualifier.Matches(both))
        {
            string inner = layout.Groups[1].Value;
            Match slot = BindingNumber.Match(inner);
            if (SetTwo.IsMatch(inner) && slot.Success)
            {
                binding = Math.Max(binding, int.Parse(slot.Groups[1].Value) + 1);
            }

            Match index = Regex.Match(inner, @"\blocation\s*=\s*(\d+)");
            if (index.Success)
            {
                location = Math.Max(location, int.Parse(index.Groups[1].Value) + 1);
            }
        }

        string block = $"\nlayout(std430, set = 2, binding = {binding}) readonly buffer {ClipSlot} {{ vec4 ulsLines[]; }};\n";
        string input = pieces ? $"layout(location = {location + 2}) in vec4 ulsUv; // @vertex TexCoord1 optional @default = vec4(0.0, 0.0, 0.0, 0.0)\n" : "";
        string indexExpr = pieces ? "mode == 2 ? int(ulsUv.x) : gl_InstanceIndex" : "gl_InstanceIndex";
        vertex = Main.Replace(vertex, "void ulsOriginal()") + block + input + $$"""
            layout(location = {{location}}) out vec3 ulsPosition;
            layout(location = {{location + 1}}) out vec4 ulsLimits;
            void main()
            {
                ulsOriginal();
                int mode = int(ulsLines[0].x);
                ulsPosition = vec3(0.0);
                ulsLimits = vec4(0.0);
                if (mode != 0) {
                    vec4 world = inverse(uVertex.ViewProj) * gl_Position;
                    ulsPosition = vec3(world.xz / world.w, 1.0);
                    int item = {{indexExpr}};
                    ulsLimits = ulsLines[item + 1];
                }
            }
            """;
        fragment = Main.Replace(fragment, "void ulsOriginal()") + block + $$"""
            layout(location = {{location}}) in vec3 ulsPosition;
            layout(location = {{location + 1}}) in vec4 ulsLimits;
            void main()
            {
                vec2 p = ulsPosition.xy;
                vec4 limits = ulsLimits;
                if (ulsPosition.z > 0.5 && !({{ULS_WellClip.Expression}})) discard;
                ulsOriginal();
            }
            """;
        return (vertex, fragment);
    }

    private static string Compile(W.Shader shader, string keywords)
    {
        try
        {
            return Stage(shader.VertexShaderFileName, W.RuntimeShaderStage.Vertex) ??
                Stage(shader.FragmentShaderFileName, W.RuntimeShaderStage.Fragment);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return e.Message;
        }

        string Stage(string file, W.RuntimeShaderStage stage)
        {
            string source = W.ShaderSourceLoader.ReadShaderSource(file);
            var names = (shader.KeywordKey + ";" + keywords).Split(';', StringSplitOptions.RemoveEmptyEntries);
            string common = string.Concat(names.Distinct().Where(n => n != "INSTANCED" && n != "OUTLINE_MRT" &&
                source.Contains(n)).Select(n => "#define " + n + " 1\n"));
            int start = source.StartsWith("#version", StringComparison.Ordinal) ? source.IndexOf('\n') + 1 : 0;
            foreach (bool texture in source.Contains("USE_TEXTURE") ? new[] { false, true } : new[] { false })
            {
                foreach (bool instanced in new[] { false, true })
                {
                    string defines = (texture ? "#define USE_TEXTURE 1\n" : "") +
                        (instanced && source.Contains("INSTANCED") ? "#define INSTANCED 1\n" : "") + common;
                    try
                    {
                        W.RuntimeShaderCompiler.Compile(source.Insert(start, defines), file, "main", W.RuntimeShaderLanguage.Glsl, stage);
                    }
                    catch (InvalidOperationException e)
                    {
                        return e.Message;
                    }
                }
            }

            return null;
        }
    }
}

[StaticConstructorOnStartup]
internal static class ULS_WellShaderStartup
{
    static ULS_WellShaderStartup()
    {
        ULS_InstancedShaders.WarmUp();
    }
}
