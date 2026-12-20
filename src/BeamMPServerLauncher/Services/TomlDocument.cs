using System.Globalization;
using System.Text;

namespace BeamMPServerLauncher.Services;

/// <summary>
/// A small, format-preserving TOML editor.
/// It understands just enough TOML for BeamMP's ServerConfig.toml (tables and
/// single-line key = value pairs of string, integer, float or boolean) and keeps
/// every other line - comments, blank lines, plugin sections, arrays - exactly
/// as it was. Only the value text of keys we explicitly <see cref="Set"/> changes.
/// See docs/DECISIONS.md for why this exists instead of a full TOML library.
/// </summary>
public sealed class TomlDocument
{
    private readonly List<string> _lines;
    private readonly string _newLine;

    private TomlDocument(List<string> lines, string newLine)
    {
        _lines = lines;
        _newLine = newLine;
    }

    public static TomlDocument Parse(string text)
    {
        string newLine = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        // A trailing newline produces one empty final element; keep it so ToString round-trips.
        return new TomlDocument(lines, newLine);
    }

    public static TomlDocument Load(string path) =>
        Parse(File.ReadAllText(path, Encoding.UTF8));

    public static TomlDocument Empty() => new(new List<string> { "" }, "\r\n");

    public override string ToString() => string.Join(_newLine, _lines);

    /// <summary>Saves atomically and keeps the previous file as <c>.bak</c>.</summary>
    public void Save(string path)
    {
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, ToString(), new UTF8Encoding(false));
        if (File.Exists(path))
            File.Replace(tmp, path, path + ".bak", ignoreMetadataErrors: true);
        else
            File.Move(tmp, path);
    }

    public bool Contains(string section, string key) => Find(section, key) is not null;

    public object? Get(string section, string key) => Find(section, key)?.Value;

    public string? GetString(string section, string key) => Get(section, key) as string;

    public long? GetInt(string section, string key) => Get(section, key) switch
    {
        long l => l,
        double d when d == Math.Floor(d) => (long)d,
        _ => null,
    };

    public bool? GetBool(string section, string key) => Get(section, key) as bool?;

    /// <summary>Sets a value, replacing only the value text, or adds the key (and section) if missing.</summary>
    public void Set(string section, string key, object value)
    {
        string formatted = FormatValue(value);
        var entry = Find(section, key);
        if (entry is not null)
        {
            string line = _lines[entry.LineIndex];
            _lines[entry.LineIndex] = line[..entry.ValueStart] + formatted + line[entry.ValueEnd..];
            return;
        }

        string newLine = $"{FormatKey(key)} = {formatted}";
        int sectionLine = FindSection(section);
        if (sectionLine < 0)
        {
            // Append a new section at the end, before the trailing empty line if present.
            int insertAt = _lines.Count;
            if (insertAt > 0 && _lines[^1].Length == 0) insertAt--;
            var block = new List<string>();
            if (insertAt > 0 && _lines[insertAt - 1].Trim().Length > 0) block.Add("");
            block.Add($"[{section}]");
            block.Add(newLine);
            _lines.InsertRange(insertAt, block);
            return;
        }

        // Insert after the last key/value line of that section.
        int last = sectionLine;
        for (int i = sectionLine + 1; i < _lines.Count; i++)
        {
            string t = _lines[i].Trim();
            if (t.StartsWith('[')) break;
            if (t.Length > 0 && !t.StartsWith('#')) last = i;
        }
        _lines.Insert(last + 1, newLine);
    }

    // ---------------------------------------------------------------- parsing

    private sealed record Entry(int LineIndex, int ValueStart, int ValueEnd, object Value);

    private int FindSection(string section)
    {
        for (int i = 0; i < _lines.Count; i++)
        {
            if (TryParseHeader(_lines[i], out string? name) && name == section)
                return i;
        }
        return -1;
    }

    private Entry? Find(string section, string key)
    {
        string current = "";
        for (int i = 0; i < _lines.Count; i++)
        {
            string line = _lines[i];
            if (TryParseHeader(line, out string? name))
            {
                current = name!;
                continue;
            }
            if (current != section) continue;
            if (TryParseKeyValue(line, out string? k, out int vs, out int ve, out object? v) && k == key)
                return new Entry(i, vs, ve, v!);
        }
        return null;
    }

    private static bool TryParseHeader(string line, out string? name)
    {
        name = null;
        string t = line.Trim();
        if (!t.StartsWith('[')) return false;
        if (t.StartsWith("[["))
        {
            // Array of tables: give it a name no real key lookup will match.
            name = "[[" + t.Trim('[', ']', ' ') + "]]";
            return true;
        }
        int end = t.IndexOf(']');
        if (end < 0) return false;
        name = t[1..end].Trim().Trim('"');
        return true;
    }

    private static bool TryParseKeyValue(string line, out string? key, out int valueStart, out int valueEnd, out object? value)
    {
        key = null; value = null; valueStart = valueEnd = 0;
        int i = 0;
        while (i < line.Length && char.IsWhiteSpace(line[i])) i++;
        if (i >= line.Length || line[i] == '#' || line[i] == '[') return false;

        // Key: bare or quoted (dotted keys are not needed for ServerConfig.toml).
        if (line[i] == '"' || line[i] == '\'')
        {
            char q = line[i];
            int close = line.IndexOf(q, i + 1);
            if (close < 0) return false;
            key = line[(i + 1)..close];
            i = close + 1;
        }
        else
        {
            int start = i;
            while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] is '_' or '-')) i++;
            if (i == start) return false;
            key = line[start..i];
        }

        while (i < line.Length && char.IsWhiteSpace(line[i])) i++;
        if (i >= line.Length || line[i] != '=') return false;
        i++;
        while (i < line.Length && (line[i] == ' ' || line[i] == '\t')) i++;
        if (i >= line.Length) return false;

        valueStart = i;
        char c = line[i];
        if (c == '"')
        {
            if (line.AsSpan(i).StartsWith("\"\"\"")) return false; // multi-line string: leave untouched
            var sb = new StringBuilder();
            int j = i + 1;
            while (j < line.Length && line[j] != '"')
            {
                if (line[j] == '\\' && j + 1 < line.Length)
                {
                    j++;
                    switch (line[j])
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case 'u' when j + 4 < line.Length:
                            sb.Append((char)Convert.ToInt32(line.Substring(j + 1, 4), 16)); j += 4; break;
                        case 'U' when j + 8 < line.Length:
                            sb.Append(char.ConvertFromUtf32(Convert.ToInt32(line.Substring(j + 1, 8), 16))); j += 8; break;
                        default: sb.Append(line[j]); break;
                    }
                }
                else sb.Append(line[j]);
                j++;
            }
            if (j >= line.Length) return false;
            valueEnd = j + 1;
            value = sb.ToString();
            return true;
        }
        if (c == '\'')
        {
            if (line.AsSpan(i).StartsWith("'''")) return false;
            int close = line.IndexOf('\'', i + 1);
            if (close < 0) return false;
            valueEnd = close + 1;
            value = line[(i + 1)..close];
            return true;
        }
        if (c == '[' || c == '{') return false; // arrays / inline tables: not edited

        int hash = line.IndexOf('#', i);
        string raw = (hash < 0 ? line[i..] : line[i..hash]).TrimEnd();
        valueEnd = i + raw.Length;
        if (raw == "true") { value = true; return true; }
        if (raw == "false") { value = false; return true; }
        string num = raw.Replace("_", "");
        if (long.TryParse(num, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long l)) { value = l; return true; }
        if (double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) { value = d; return true; }
        value = raw; // unknown literal (dates etc.): expose as raw text
        return true;
    }

    // ---------------------------------------------------------------- writing

    private static string FormatKey(string key) =>
        key.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-') ? key : FormatString(key);

    internal static string FormatValue(object value) => value switch
    {
        bool b => b ? "true" : "false",
        int n => n.ToString(CultureInfo.InvariantCulture),
        long n => n.ToString(CultureInfo.InvariantCulture),
        double d => FormatDouble(d),
        float f => FormatDouble(f),
        string s => FormatString(s),
        _ => throw new ArgumentException($"Unsupported TOML value type {value.GetType()}"),
    };

    private static string FormatDouble(double d)
    {
        string s = d.ToString("R", CultureInfo.InvariantCulture);
        return s.Contains('.') || s.Contains('E') || s.Contains('e') ? s : s + ".0";
    }

    private static string FormatString(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char ch in s)
        {
            switch (ch)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (char.IsControl(ch)) sb.Append($"\\u{(int)ch:X4}");
                    else sb.Append(ch);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }
}
