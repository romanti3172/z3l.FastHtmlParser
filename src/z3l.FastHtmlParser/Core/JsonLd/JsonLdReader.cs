using System.Buffers;
using System.Text;
using System.Text.Json;

namespace z3l.FastHtmlParser.Core.JsonLd;

/// <summary>
/// The JSON-LD blocks of a page (<c>&lt;script type="application/ld+json"&gt;</c>) read into items. A block is read
/// as it is first; when that fails, the mistakes sites make are put right and it is read again.
/// </summary>
internal static class JsonLdReader
{
    private const int MaxArrayDepth = 8;

    private static readonly JsonReaderOptions Options = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
        MaxDepth = 64,
        AllowMultipleValues = true, // {...}{...} and {...} {...}: objects one after another
    };

    public static StructuredData Read(HtmlParser document)
    {
        var data = document.Data;
        var source = document.Source;
        int count = data.Count;
        List<StructuredItem>? items = null;
        List<StructuredDataError>? errors = null;

        for (int i = 0; i < count; i++)
        {
            ref readonly var node = ref data.Node(i);
            if (node.Key != (int)HtmlTag.Script || node.InnerStart <= 0 || node.InnerEnd < node.InnerStart) continue;
            if (!IsJsonLd(data[i].AttributeByName("type"))) continue;

            var text = Clean(source.Slice(node.InnerStart, node.InnerEnd - node.InnerStart + 1));
            if (text.IsEmpty) continue;

            var values = ReadValues(text, out var error);
            if (error != null)
            {
                (errors ??= []).Add(new StructuredDataError(StructuredDataSource.JsonLd, node.Start, error));
            }
            foreach (var value in values)
            {
                Add(value, node.Start, items ??= [], 0);
            }
        }

        return new StructuredData(items ?? [], errors ?? [], document.PageUri);
    }

    /// <summary>"application/ld+json", in any case, with spaces or with parameters after a ';'.</summary>
    internal static bool IsJsonLd(string? type)
    {
        if (string.IsNullOrEmpty(type)) return false;
        var span = type.AsSpan();
        int semicolon = span.IndexOf(';');
        if (semicolon >= 0) span = span[..semicolon];
        return span.Trim().Equals("application/ld+json", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The block without what wraps the JSON: spaces, <c>&lt;!-- --&gt;</c>, CDATA, a trailing ';' or ','.</summary>
    internal static ReadOnlySpan<char> Clean(ReadOnlySpan<char> text)
    {
        while (true)
        {
            int length = text.Length;
            text = text.Trim();
            if (text.StartsWith("<!--")) text = text[4..];
            if (text.EndsWith("-->")) text = text[..^3];
            if (text.StartsWith("<![CDATA[")) text = text[9..];
            if (text.EndsWith("]]>")) text = text[..^3];
            // "//<![CDATA[" and "//]]>" are comments, which the reader skips
            text = text.TrimEnd(" \t\r\n;,");
            if (text.Length == length) return text;
        }
    }

    /// <summary>The values of the block; when it cannot be read, those read before the mistake and its message.</summary>
    internal static List<JsonElement> ReadValues(ReadOnlySpan<char> text, out string? error, bool decoded = false)
    {
        var values = new List<JsonElement>();
        if (TryRead(text, values, out error)) return values;

        // raw line breaks and tabs in strings, \' and other escapes JSON does not have
        var partial = values;
        string? repaired = Repair(text);
        if (repaired != null)
        {
            var second = new List<JsonElement>();
            if (TryRead(repaired, second, out _)) { error = null; return second; }
            if (second.Count > partial.Count) partial = second;
        }

        // {...},{...}: objects with commas between them, as if in an array
        if (text[0] == '{')
        {
            var third = new List<JsonElement>();
            if (TryRead("[" + (repaired ?? text.ToString()) + "]", third, out _)) { error = null; return third; }
        }

        // the whole block escaped as HTML: {&quot;@type&quot;:&quot;Product&quot;}
        if (!decoded && partial.Count == 0 && (text.Contains("&quot;", StringComparison.Ordinal) || text.Contains("&#34;", StringComparison.Ordinal)))
        {
            var fourth = ReadValues(Clean(HtmlDecodeCore.HtmlDecode(text)), out var decodedError, decoded: true);
            if (decodedError == null) { error = null; return fourth; }
            if (fourth.Count > 0) partial = fourth;
        }
        return partial;
    }

    private static bool TryRead(ReadOnlySpan<char> text, List<JsonElement> values, out string? error)
    {
        if (ReplaceLoneSurrogateEscapes(text) is { } replaced) text = replaced;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetMaxByteCount(text.Length));
        try
        {
            int length = Encoding.UTF8.GetBytes(text, buffer);
            var reader = new Utf8JsonReader(buffer.AsSpan(0, length), Options);
            while (reader.Read())
            {
                values.Add(JsonElement.ParseValue(ref reader)); // a copy of its own: the buffer goes back to the pool
            }
            error = null;
            return true;
        }
        catch (JsonException e)
        {
            error = e.Message;
            return false;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// The text with every <c>\uD800</c>–<c>\uDFFF</c> escape that is not one half of a pair written as <c>�</c>.
    /// System.Text.Json reads such an escape but then throws on every string that has it; the replacement has the
    /// same length, so the positions in an error message do not move. Null when there is none.
    /// </summary>
    internal static string? ReplaceLoneSurrogateEscapes(ReadOnlySpan<char> text)
    {
        char[]? result = null;
        int i = text.IndexOf('\\');
        if (i < 0) return null;
        while (i < text.Length - 1)
        {
            if (text[i] != '\\') { i++; continue; }
            if (text[i + 1] != 'u') { i += 2; continue; } // \\, \" and the like: the next char is not an escape of its own
            int unit = Hex4(text, i + 2);
            if (unit < 0xD800 || unit > 0xDFFF) { i += 2; continue; }
            if (unit <= 0xDBFF && i + 11 < text.Length && text[i + 6] == '\\' && text[i + 7] == 'u'
                && Hex4(text, i + 8) is >= 0xDC00 and <= 0xDFFF)
            {
                i += 12; // a pair
                continue;
            }
            result ??= text.ToArray();
            "\\uFFFD".AsSpan().CopyTo(result.AsSpan(i));
            i += 6;
        }
        return result == null ? null : new string(result);

        static int Hex4(ReadOnlySpan<char> s, int start)
        {
            if (start + 4 > s.Length) return -1;
            int value = 0;
            for (int k = start; k < start + 4; k++)
            {
                int digit = HexDigit(s[k]);
                if (digit < 0) return -1;
                value = value * 16 + digit;
            }
            return value;
        }

        static int HexDigit(char c) => c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'a' and <= 'f' => c - 'a' + 10,
            >= 'A' and <= 'F' => c - 'A' + 10,
            _ => -1,
        };
    }

    /// <summary>
    /// The text with what breaks JSON inside strings put right: control chars (a line break, a tab) escaped,
    /// <c>\'</c> made a plain quote, a backslash before a char that is no escape made a backslash of its own.
    /// Null when there was nothing to change.
    /// </summary>
    internal static string? Repair(ReadOnlySpan<char> text)
    {
        var builder = new StringBuilder(text.Length + 16);
        bool inString = false, changed = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (!inString)
            {
                if (c == '"') inString = true;
                builder.Append(c);
                continue;
            }

            if (c == '"')
            {
                inString = false;
                builder.Append(c);
            }
            else if (c == '\\')
            {
                char next = i + 1 < text.Length ? text[i + 1] : '\0';
                if (next is '"' or '\\' or '/' or 'b' or 'f' or 'n' or 'r' or 't')
                {
                    builder.Append(c).Append(next);
                    i++;
                }
                else if (next == 'u' && i + 5 < text.Length && IsHex(text.Slice(i + 2, 4)))
                {
                    builder.Append(text.Slice(i, 6));
                    i += 5;
                }
                else if (next == '\'')
                {
                    builder.Append('\'');
                    i++;
                    changed = true;
                }
                else
                {
                    builder.Append(@"\\");
                    changed = true;
                }
            }
            else if (c < ' ')
            {
                builder.Append(c switch
                {
                    '\n' => @"\n",
                    '\r' => @"\r",
                    '\t' => @"\t",
                    _ => $"\\u{(int)c:x4}",
                });
                changed = true;
            }
            else
            {
                builder.Append(c);
            }
        }
        return changed ? builder.ToString() : null;

        static bool IsHex(ReadOnlySpan<char> s)
        {
            foreach (char h in s)
            {
                if (!char.IsAsciiHexDigit(h)) return false;
            }
            return true;
        }
    }

    /// <summary>The items of a value: an object (or the items of its "@graph"), the objects of an array.</summary>
    private static void Add(JsonElement value, int position, List<StructuredItem> items, int depth)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            if (depth >= MaxArrayDepth) return;
            foreach (var item in value.EnumerateArray()) Add(item, position, items, depth + 1);
            return;
        }
        if (value.ValueKind != JsonValueKind.Object) return;

        if (value.TryGetProperty("@graph", out var graph))
        {
            // the object itself only when it is an item too: {"@context":...,"@graph":[...]} is not
            if (value.TryGetProperty("@type", out _)) items.Add(new StructuredItem(value, StructuredDataSource.JsonLd, position));
            if (depth < MaxArrayDepth) Add(graph, position, items, depth + 1);
            return;
        }

        foreach (var property in value.EnumerateObject())
        {
            if (property.Name != "@context")
            {
                items.Add(new StructuredItem(value, StructuredDataSource.JsonLd, position));
                return;
            }
        }
    }
}
