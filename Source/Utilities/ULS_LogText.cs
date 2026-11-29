using System.Text;

namespace Universal_Lift_Structure;

internal static class ULS_LogText
{
    private const string Prefix = "[ULS]";

    internal enum Level
    {
        Invalid,
        Frag,
        Throw,
        Error,
        Warning,
        Info
    }

    internal readonly struct KeyInfo
    {
        internal readonly Level level;

        internal readonly string impact;

        internal KeyInfo(Level level, string impact)
        {
            this.level = level;
            this.impact = impact;
        }
    }

    private enum Kind
    {
        Message,
        Warning,
        Error,
        ErrorOnce,
        WarningOnce
    }

    private readonly struct Pending
    {
        internal readonly Kind kind;
        internal readonly int onceKey;
        internal readonly string key;
        internal readonly object[] args;

        internal Pending(Kind kind, int onceKey, string key, object[] args)
        {
            this.kind = kind;
            this.onceKey = onceKey;
            this.key = key;
            this.args = args;
        }
    }

    internal static readonly string[] Impacts = { "Loss", "Save", "Gameplay", "Visual", "Internal" };

    private static readonly object PendingLock = new();
    private static List<Pending> pending;

    internal static bool LanguageReady => LanguageDatabase.activeLanguage != null;

    internal static KeyInfo Parse(string key)
    {
        string[] seg = key.Split('_');
        if (seg.Length < 5 || seg[0] != "ULS" || seg[1] != "Log")
        {
            return default;
        }

        if (seg.Length == 5 && seg[2] == "Frag" && IsPascal(seg[3]) && IsPascal(seg[4]))
        {
            return new KeyInfo(Level.Frag, null);
        }

        Level level = seg[2] switch
        {
            "Throw" => Level.Throw,
            "Error" => Level.Error,
            "Warning" => Level.Warning,
            "Info" => Level.Info,
            _ => Level.Invalid
        };
        if (seg.Length != 6 || level == Level.Invalid || Array.IndexOf(Impacts, seg[3]) < 0
            || !IsPascal(seg[4]) || !IsPascal(seg[5]))
        {
            return default;
        }

        return new KeyInfo(level, seg[3]);
    }

    private static bool IsPascal(string segment)
    {
        if (segment.Length == 0 || !char.IsUpper(segment[0]))
        {
            return false;
        }

        foreach (char c in segment)
        {
            if (!char.IsLetterOrDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    internal static void Report(string key, params object[] args)
    {
        Kind kind = Parse(key).level switch
        {
            Level.Error => Kind.Error,
            Level.Warning => Kind.Warning,
            Level.Info => Kind.Message,
            _ => Mismatch(key, nameof(Report))
        };
        Emit(kind, 0, key, args);
    }

    internal static void ReportOnce(string key, int subject, params object[] args)
    {
        Kind kind = Parse(key).level switch
        {
            Level.Error => Kind.ErrorOnce,
            Level.Warning => Kind.WarningOnce,
            _ => Mismatch(key, nameof(ReportOnce))
        };
        Emit(kind, HashCode.Combine(key, subject), key, args);
    }

    internal static string ThrowText(string key, params object[] args)
    {
        if (Parse(key).level != Level.Throw)
        {
            Mismatch(key, nameof(ThrowText));
        }

        if (!LanguageReady)
        {
            lock (PendingLock)
            {
                (pending ??= new List<Pending>()).Add(new Pending(Kind.Error, 0, key, args));
            }

            return Head(key, translate: false) + FormatMissing(key, args);
        }

        return Render(key, args);
    }

    internal static string Format(string key, params object[] args)
    {
        if (Parse(key).level != Level.Frag)
        {
            Mismatch(key, nameof(Format));
        }

        return Body(key, args);
    }

    internal static Part Fragment(string key, params object[] args)
    {
        if (Parse(key).level != Level.Frag)
        {
            Mismatch(key, nameof(Fragment));
        }

        return new Part(key, args);
    }

    internal static Part Term(string key)
    {
        if (key.StartsWith("ULS_Log_", StringComparison.Ordinal))
        {
            Mismatch(key, nameof(Term));
        }

        return new Part(key, Array.Empty<object>());
    }

    internal sealed class Part
    {
        private readonly string key;
        private readonly object[] args;

        internal Part(string key, object[] args)
        {
            this.key = key;
            this.args = args;
        }

        public override string ToString() => Body(key, args);

        internal string Raw() => FormatMissing(key, args);
    }

    internal static void FlushPending()
    {
        if (!LanguageReady)
        {
            return;
        }

        List<Pending> drained;
        lock (PendingLock)
        {
            drained = pending;
            pending = null;
        }

        if (drained == null)
        {
            return;
        }

        foreach (Pending entry in drained)
        {
            Write(entry.kind, entry.onceKey, Render(entry.key, entry.args));
        }
    }

    private static void Emit(Kind kind, int onceKey, string key, object[] args)
    {
        if (!LanguageReady)
        {
            lock (PendingLock)
            {
                (pending ??= new List<Pending>()).Add(new Pending(kind, onceKey, key, args));
            }

            return;
        }

        if (pending != null)
        {
            FlushPending();
        }

        Write(kind, onceKey, Render(key, args));
    }

    private static void Write(Kind kind, int onceKey, string text)
    {
        switch (kind)
        {
            case Kind.Message:
                Log.Message(text);
                break;
            case Kind.Warning:
                Log.Warning(text);
                break;
            case Kind.Error:
                Log.Error(text);
                break;
            case Kind.ErrorOnce:
                Log.ErrorOnce(text, onceKey);
                break;
            case Kind.WarningOnce:
                Log.WarningOnce(text, onceKey);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }
    }

    private static Kind Mismatch(string key, string api)
    {
        Log.ErrorOnce(Prefix + " 日志 Key 与取用方法不配 / 日誌 Key 與取用方法不配 / Log key does not match the API: "
                      + key + " → " + api, HashCode.Combine(key, api));
        return Kind.Error;
    }

    private static string Render(string key, object[] args) => Head(key, translate: true) + Body(key, args);

    private static string Head(string key, bool translate)
    {
        string impact = Parse(key).impact;
        if (impact == null)
        {
            return Prefix + " ";
        }

        string label = translate && TryGetTemplate("ULS_Log_Frag_Impact_" + impact, out string text) ? text : impact;
        return Prefix + "[" + label + "] ";
    }

    private static string Body(string key, object[] args)
    {
        if (!LanguageReady)
        {
            Log.ErrorOnce(Prefix + " 语言加载前取日志文本 / 語言載入前取日誌文本 / Log text formatted before language load: " + key,
                key.GetHashCode() ^ 0x4C4F4721);
            return FormatMissing(key, args);
        }

        if (!TryGetTemplate(key, out string template))
        {
            Log.ErrorOnce(Prefix + " 日志文本缺 Key / 日誌文本缺 Key / Missing log text key: " + key, key.GetHashCode());
            return FormatMissing(key, args);
        }

        return Fill(template, args);
    }

    internal static string Template(string key)
    {
        if (!LanguageReady || !TryGetTemplate(key, out string template))
        {
            throw new InvalidOperationException(Prefix + " 日志文本缺 Key / 日誌文本缺 Key / Missing log text key: " + key);
        }

        return template;
    }

    private static bool TryGetTemplate(string key, out string template)
    {
        if (LanguageReady && (LanguageDatabase.activeLanguage.TryGetTextFromKey(key, out TaggedString text)
                              || (LanguageDatabase.defaultLanguage != null
                                  && LanguageDatabase.defaultLanguage.TryGetTextFromKey(key, out text))))
        {
            template = text.RawText;
            return true;
        }

        template = null;
        return false;
    }

    private static string Fill(string template, object[] args)
    {
        if (args == null || args.Length == 0 || template.IndexOf('{') < 0)
        {
            return template;
        }

        StringBuilder sb = new(template.Length + 32);
        int i = 0;
        while (i < template.Length)
        {
            char c = template[i];
            if (c == '{')
            {
                int close = template.IndexOf('}', i + 1);
                if (close > i + 1 && int.TryParse(template.AsSpan(i + 1, close - i - 1), out int index)
                    && index >= 0 && index < args.Length)
                {
                    sb.Append(args[index]?.ToString());
                    i = close + 1;
                    continue;
                }
            }

            sb.Append(c);
            i++;
        }

        return sb.ToString();
    }

    private static string FormatMissing(string key, object[] args)
    {
        if (args == null || args.Length == 0)
        {
            return key;
        }

        return key + " (" + string.Join(", ", args.Select(arg => arg is Part part ? part.Raw() : arg?.ToString())) + ")";
    }
}

[StaticConstructorOnStartup]
internal static class ULS_LogTextFlush
{
    static ULS_LogTextFlush()
    {
        ULS_LogText.FlushPending();
    }
}
