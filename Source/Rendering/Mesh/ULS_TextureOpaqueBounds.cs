using System.Globalization;
using System.IO;
using System.Text;
using Waylith.Assets;

namespace Universal_Lift_Structure;

internal static class ULS_TextureOpaqueBounds
{
    private const string FormatLine = "#uls-texture-bounds\tv3";
    private const string ColumnLine =
        "gameVersion\tsourcePath\twidth\theight\tfingerprint\tminU\tmaxU\tminV\tmaxV";
    private const byte OpaqueAlphaThreshold = 128;

    private readonly struct Key : IEquatable<Key>
    {
        public readonly string sourcePath;
        public readonly int width;
        public readonly int height;
        public readonly string fingerprint;

        public Key(string sourcePath, int width, int height, string fingerprint)
        {
            this.sourcePath = sourcePath;
            this.width = width;
            this.height = height;
            this.fingerprint = fingerprint;
        }

        public bool Equals(Key other)
        {
            return width == other.width && height == other.height
                && string.Equals(sourcePath, other.sourcePath, StringComparison.Ordinal)
                && string.Equals(fingerprint, other.fingerprint, StringComparison.Ordinal);
        }

        public override bool Equals(object obj)
        {
            return obj is Key other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(sourcePath, width, height, fingerprint);
        }
    }

    private readonly struct Bounds
    {
        public readonly bool measured;
        public readonly bool transparent;
        public readonly float minU;
        public readonly float maxU;
        public readonly float minV;
        public readonly float maxV;

        public Bounds(bool measured, float minU, float maxU, float minV, float maxV, bool transparent = false)
        {
            this.measured = measured;
            this.transparent = transparent;
            this.minU = minU;
            this.maxU = maxU;
            this.minV = minV;
            this.maxV = maxV;
        }

        public static Bounds Failed => new Bounds(measured: false, 0f, 1f, 0f, 1f);

        public static Bounds Transparent => new Bounds(measured: false, 0f, 1f, 0f, 1f, transparent: true);
    }

    private static readonly Dictionary<Key, Bounds> cache = new();
    private static readonly Dictionary<Texture2D, Bounds> byTexture = new();

    private static bool fileLoaded;
    private static string cacheFilePath;

    internal static bool IsEmpty => cache.Count == 0 && byTexture.Count == 0 && !fileLoaded;

    internal static string CacheFilePath
    {
        get => cacheFilePath ??= Path.Combine(GenFilePaths.ConfigFolderPath, "UniversalLiftStructure",
            "texture-bounds.tsv");
    }

    internal static void ResetMemory()
    {
        cache.Clear();
        byTexture.Clear();
        fileLoaded = false;
    }

    internal static bool TryGetBounds(Texture2D tex, out Rect uvRect)
    {
        uvRect = new Rect(0f, 0f, 1f, 1f);
        if (tex == null)
        {
            return false;
        }

        Bounds bounds = Lookup(tex);
        uvRect = new Rect(bounds.minU, bounds.minV, bounds.maxU - bounds.minU, bounds.maxV - bounds.minV);
        return bounds.measured;
    }

    internal static bool IsFullyTransparent(Texture2D tex)
    {
        return tex != null && Lookup(tex).transparent;
    }

    private static Bounds Lookup(Texture2D tex)
    {
        if (!byTexture.TryGetValue(tex, out Bounds bounds))
        {
            if (TryGetKey(tex, out Key key))
            {
                EnsureFileLoaded();
                if (!cache.TryGetValue(key, out bounds))
                {
                    bounds = Measure(tex);
                    cache.Add(key, bounds);
                    AppendRow(key, bounds);
                }
            }
            else
            {
                bounds = Measure(tex);
            }

            byTexture.Add(tex, bounds);
        }

        return bounds;
    }

    internal static bool TryGetVerticalBounds(Texture2D tex, out float minV, out float maxV)
    {
        bool measured = TryGetBounds(tex, out Rect uvRect);
        minV = uvRect.yMin;
        maxV = uvRect.yMax;
        return measured;
    }

    private static Bounds Measure(Texture2D tex)
    {
        Waylith.Rendering.Texture2D core = tex.CoreTexture;
        if (core == null || !(core.IsReadable || core.SourcePath != null))
        {
            return Bounds.Failed;
        }

        int width = tex.width;
        int height = tex.height;
        byte[] alpha = ReadAlphaBottomUp(tex, core, width, height);

        Bounds result = Bounds.Failed;
        if (width > 0 && height > 0 && alpha != null)
        {
            int minCol = width;
            int maxCol = -1;
            int minRow = height;
            int maxRow = -1;
            for (int row = 0; row < height; row++)
            {
                int rowStart = row * width;
                for (int x = 0; x < width; x++)
                {
                    if (alpha[rowStart + x] <= OpaqueAlphaThreshold)
                    {
                        continue;
                    }

                    if (x < minCol)
                    {
                        minCol = x;
                    }

                    if (x > maxCol)
                    {
                        maxCol = x;
                    }

                    if (row < minRow)
                    {
                        minRow = row;
                    }

                    if (row > maxRow)
                    {
                        maxRow = row;
                    }
                }
            }

            result = maxCol >= 0
                ? new Bounds(measured: true, minCol / (float)width, (maxCol + 1) / (float)width,
                    minRow / (float)height, (maxRow + 1) / (float)height)
                : Bounds.Transparent;
        }

        return result;
    }

    private static byte[] ReadAlphaBottomUp(Texture2D tex, Waylith.Rendering.Texture2D core, int width, int height)
    {
        byte[] alpha = new byte[width * height];
        byte[] rgba = core.EnsureCpuData()?.GetRgba32OrNull();
        if (rgba != null)
        {
            if (rgba.Length < alpha.Length * 4)
            {
                return null;
            }

            for (int row = 0; row < height; row++)
            {
                int rowStart = row * width;
                int sourceStart = (height - 1 - row) * width;
                for (int x = 0; x < width; x++)
                {
                    alpha[rowStart + x] = rgba[(sourceStart + x) * 4 + 3];
                }
            }

            return alpha;
        }

#pragma warning disable RS0030
        Color32[] pixels = tex.GetPixels32();
#pragma warning restore RS0030
        if (pixels.Length < alpha.Length)
        {
            return null;
        }

        for (int i = 0; i < alpha.Length; i++)
        {
            alpha[i] = pixels[i].a;
        }

        return alpha;
    }

    private static bool TryGetKey(Texture2D tex, out Key key)
    {
        key = default;
        string sourcePath = tex.CoreTexture?.SourcePath;
        if (sourcePath == null || !TryGetFingerprint(sourcePath, out string fingerprint))
        {
            return false;
        }

        key = new Key(sourcePath, tex.width, tex.height, fingerprint);
        return true;
    }

    private static bool TryGetFingerprint(string sourcePath, out string fingerprint)
    {
        if (ContentPack.TryGetTextureContentHash(sourcePath, out string hash))
        {
            fingerprint = hash;
            return true;
        }

        FileInfo file = new FileInfo(sourcePath);
        if (!file.Exists)
        {
            fingerprint = null;
            return false;
        }

        fingerprint = file.Length.ToString(CultureInfo.InvariantCulture) + ":"
            + file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture);
        return true;
    }

    private static void EnsureFileLoaded()
    {
        if (fileLoaded)
        {
            return;
        }

        fileLoaded = true;
        string path = CacheFilePath;
        if (!File.Exists(path))
        {
            return;
        }

        string[] lines = File.ReadAllLines(path);
        if (lines.Length < 2 || !string.Equals(lines[0], FormatLine, StringComparison.Ordinal))
        {
            cache.Clear();
            WriteTable(null);
            return;
        }

        string gameVersion = CurrentGameVersion;
        Dictionary<Key, Bounds> loaded = new Dictionary<Key, Bounds>();
        int invalid = 0;
        int stale = 0;
        int total = Math.Max(0, lines.Length - 2);
        for (int i = 2; i < lines.Length; i++)
        {
            string[] cells = lines[i].Split('\t');
            if (cells.Length == 9 && !string.Equals(cells[0], gameVersion, StringComparison.Ordinal))
            {
                stale++;
                continue;
            }

            if (cells.Length != 9
                || !int.TryParse(cells[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int width)
                || !int.TryParse(cells[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int height))
            {
                invalid++;
                continue;
            }

            bool measured;
            bool transparent = false;
            float minU = 0f;
            float maxU = 0f;
            float minV = 0f;
            float maxV = 0f;
            if (cells[5] == "-" && cells[6] == "-" && cells[7] == "-" && cells[8] == "-")
            {
                measured = false;
            }
            else if (cells[5] == TransparentCell && cells[6] == TransparentCell && cells[7] == TransparentCell
                     && cells[8] == TransparentCell)
            {
                measured = false;
                transparent = true;
            }
            else if (float.TryParse(cells[5], NumberStyles.Float, CultureInfo.InvariantCulture, out minU)
                && float.TryParse(cells[6], NumberStyles.Float, CultureInfo.InvariantCulture, out maxU)
                && float.TryParse(cells[7], NumberStyles.Float, CultureInfo.InvariantCulture, out minV)
                && float.TryParse(cells[8], NumberStyles.Float, CultureInfo.InvariantCulture, out maxV))
            {
                measured = true;
            }
            else
            {
                invalid++;
                continue;
            }

            Key key = new Key(cells[1], width, height, cells[4]);
            if (loaded.ContainsKey(key))
            {
                invalid++;
            }

            loaded[key] = transparent ? Bounds.Transparent : new Bounds(measured, minU, maxU, minV, maxV);
        }

        cache.Clear();
        foreach (KeyValuePair<Key, Bounds> pair in loaded)
        {
            cache.Add(pair.Key, pair.Value);
        }

        if (stale > 0 || invalid > total / 2)
        {
            WriteTable(loaded);
        }

        if (invalid > 0)
        {
            ULS_LogText.Report("ULS_Log_Warning_Internal_TextureOpaqueBounds_InvalidRowsDropped", invalid, total);
        }
    }

    private static void AppendRow(Key key, Bounds bounds)
    {
        string path = CacheFilePath;
        string directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (!File.Exists(path))
        {
            File.AppendAllText(path, FormatLine + "\n" + ColumnLine + "\n");
        }

        File.AppendAllText(path, RowText(key, bounds));
    }

    private static void WriteTable(Dictionary<Key, Bounds> rows)
    {
        string path = CacheFilePath;
        string directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        StringBuilder text = new StringBuilder();
        text.Append(FormatLine).Append('\n');
        text.Append(ColumnLine).Append('\n');
        if (rows != null)
        {
            foreach (KeyValuePair<Key, Bounds> pair in rows)
            {
                text.Append(RowText(pair.Key, pair.Value));
            }
        }

        string temp = path + ".tmp";
        File.WriteAllText(temp, text.ToString());
        File.Move(temp, path, overwrite: true);
    }

    private const string TransparentCell = "~";

    private static string RowText(Key key, Bounds bounds)
    {
        string unmeasured = bounds.transparent ? TransparentCell : "-";
        string[] cells =
        {
            CurrentGameVersion,
            key.sourcePath,
            key.width.ToString(CultureInfo.InvariantCulture),
            key.height.ToString(CultureInfo.InvariantCulture),
            key.fingerprint,
            bounds.measured ? bounds.minU.ToString("R", CultureInfo.InvariantCulture) : unmeasured,
            bounds.measured ? bounds.maxU.ToString("R", CultureInfo.InvariantCulture) : unmeasured,
            bounds.measured ? bounds.minV.ToString("R", CultureInfo.InvariantCulture) : unmeasured,
            bounds.measured ? bounds.maxV.ToString("R", CultureInfo.InvariantCulture) : unmeasured
        };
        return string.Join("\t", cells) + "\n";
    }

    private static string CurrentGameVersion => VersionControl.CurrentVersionStringWithRev;
}
