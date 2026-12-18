using System.Globalization;
using System.Text.Json;
using z3l.FastHtmlParser.Core;

namespace z3l.FastHtmlParser;

/// <summary>
/// One item of the structured data of a page: a product, an offer, a breadcrumb list, an article, a person… with its
/// properties as the page wrote them.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Value"/> is the item in the form of JSON-LD, whatever the source: an object with <c>"@type"</c>,
/// maybe <c>"@id"</c>, and its properties, where an item inside it is an object and a property given more than once
/// is an array.
/// </para>
/// <para>
/// Sites write the same thing in different ways: a price as <c>1990</c> or <c>"1990"</c>, one image as a string
/// and several as an array, a brand as <c>"Apple"</c> or <c>{"@type":"Brand","name":"Apple"}</c>. The Get methods
/// take each of these: a number and a string give the same <see cref="GetString"/> and <see cref="GetDecimal"/>,
/// an array gives its first value, and <see cref="GetItems"/> follows an <c>{"@id":...}</c> reference to the item
/// with that id. Read through them rather than through <see cref="Value"/>.
/// </para>
/// </remarks>
public sealed class StructuredItem
{
    private static readonly string[] SchemaPrefixes =
        ["https://schema.org/", "http://schema.org/", "https://www.schema.org/", "http://www.schema.org/", "schema:"];

    internal StructuredItem(JsonElement value, StructuredDataSource source, int position)
    {
        Value = value;
        Source = source;
        Position = position;
        Types = TypesOf(value);
        Id = IdOf(value);
    }

    /// <summary>
    /// The types (<c>"@type"</c>) without the schema.org prefix: <c>"https://schema.org/Product"</c> gives
    /// <c>"Product"</c>. Empty when the item has none. A type of another vocabulary is kept whole.
    /// </summary>
    public IReadOnlyList<string> Types { get; }

    /// <summary>The <c>"@id"</c> as it is written (often an address or <c>"#product"</c>); null when there is none.</summary>
    public string? Id { get; }

    /// <summary>Where the item was written.</summary>
    public StructuredDataSource Source { get; }

    /// <summary>Where its block starts in the page: the index of the char of <c>&lt;script</c>. An item inside another one has the position of that one.</summary>
    public int Position { get; }

    /// <summary>The item as a JSON object, in the form of JSON-LD. It does not need to be disposed.</summary>
    public JsonElement Value { get; }

    internal StructuredData? Owner { get; set; }

    /// <summary>
    /// Whether the item is of the type, compared without the schema.org prefix and the case. Only the type itself:
    /// a <c>NewsArticle</c> is not an <c>Article</c> here.
    /// </summary>
    public bool Is(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        type = ShortType(type);
        foreach (var t in Types)
        {
            if (string.Equals(t, type, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>Whether the item has the property, whatever its value.</summary>
    public bool Has(string property) => Value.ValueKind == JsonValueKind.Object && Value.TryGetProperty(property, out _);

    /// <summary>
    /// The value of the property as text: a string trimmed and with HTML entities decoded (sites put
    /// <c>&amp;amp;</c> and <c>&amp;nbsp;</c> into JSON), a number as it is written, true or false; the first one
    /// of an array; the <c>"@value"</c> of a value object. Null when the property is missing, empty or an item.
    /// </summary>
    public string? GetString(string property)
    {
        return Get(property, out var value) ? Text(value) : null;
    }

    /// <summary>Every value of the property as text (see <see cref="GetString"/>): one for a single value, those of an array, none when missing.</summary>
    public IReadOnlyList<string> GetStrings(string property)
    {
        if (!Get(property, out var value)) return [];
        if (value.ValueKind != JsonValueKind.Array) return Text(value) is { } one ? [one] : [];

        var list = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (Text(item) is { } text) list.Add(text);
        }
        return list;
    }

    /// <summary>
    /// The value of the property as a number: a JSON number, or a string such as <c>"1990"</c>, <c>"1 990,50"</c> or
    /// <c>"1,990.50"</c> (spaces and the thousands separator are dropped). The first one of an array. Null when the
    /// property is missing or is not a number.
    /// </summary>
    public decimal? GetDecimal(string property)
    {
        return Get(property, out var value) ? Number(value) : null;
    }

    /// <summary>
    /// The value of the property as an address, made absolute against the address of the page when it has one: a
    /// string, or the <c>"url"</c>, <c>"contentUrl"</c> or <c>"@id"</c> of an item (an <c>ImageObject</c>). The first
    /// one of an array. Null when missing.
    /// </summary>
    public string? GetUrl(string property)
    {
        return Get(property, out var value) ? Url(value) : null;
    }

    /// <summary>Every address of the property (see <see cref="GetUrl"/>), such as all the images of a product.</summary>
    public IReadOnlyList<string> GetUrls(string property)
    {
        if (!Get(property, out var value)) return [];
        if (value.ValueKind != JsonValueKind.Array) return Url(value) is { } one ? [one] : [];

        var list = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (Url(item) is { } url) list.Add(url);
        }
        return list;
    }

    /// <summary>The first item of the property (see <see cref="GetItems"/>); null when there is none.</summary>
    public StructuredItem? GetItem(string property) => GetItems(property).FirstOrDefault();

    /// <summary>
    /// The items of the property: one for an object, those of an array. A reference (<c>{"@id":"#offer"}</c>) gives
    /// the item with that id on the page when there is one. Strings and numbers are not items: read them with
    /// <see cref="GetString"/>.
    /// </summary>
    public IReadOnlyList<StructuredItem> GetItems(string property)
    {
        if (!Get(property, out var value)) return [];
        if (value.ValueKind == JsonValueKind.Object) return [Item(value)];
        if (value.ValueKind != JsonValueKind.Array) return [];

        var list = new List<StructuredItem>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object) list.Add(Item(item));
        }
        return list;
    }

    /// <summary>The types and the id, for the debugger.</summary>
    public override string ToString() => (Types.Count == 0 ? "(no type)" : string.Join(", ", Types)) + (Id == null ? "" : " " + Id);

    internal StructuredItem Nested(JsonElement value) => new(value, Source, Position) { Owner = Owner };

    private StructuredItem Item(JsonElement value)
    {
        if (IsReference(value) && IdOf(value) is { } id && Owner?.FindById(id) is { } target) return target;
        return Nested(value);
    }

    private bool Get(string property, out JsonElement value)
    {
        ArgumentNullException.ThrowIfNull(property);
        if (Value.ValueKind == JsonValueKind.Object && Value.TryGetProperty(property, out value)) return true;
        value = default;
        return false;
    }

    // ----- values -----

    private static string? Text(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                var text = value.GetString();
                if (string.IsNullOrEmpty(text)) return null;
                if (text.Contains('&')) text = HtmlDecodeCore.HtmlDecode(text);
                text = text.Trim();
                return text.Length == 0 ? null : text;
            case JsonValueKind.Number:
                return value.GetRawText();
            case JsonValueKind.True:
                return "true";
            case JsonValueKind.False:
                return "false";
            case JsonValueKind.Array:
                foreach (var item in value.EnumerateArray())
                {
                    if (Text(item) is { } first) return first;
                }
                return null;
            case JsonValueKind.Object:
                return value.TryGetProperty("@value", out var inner) && inner.ValueKind != JsonValueKind.Object ? Text(inner) : null;
            default:
                return null;
        }
    }

    private static decimal? Number(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                return value.TryGetDecimal(out var number) ? number : null;
            case JsonValueKind.String:
                return ParseNumber(Text(value));
            case JsonValueKind.Array:
                foreach (var item in value.EnumerateArray())
                {
                    if (Number(item) is { } first) return first;
                }
                return null;
            case JsonValueKind.Object:
                return value.TryGetProperty("@value", out var inner) && inner.ValueKind != JsonValueKind.Object ? Number(inner) : null;
            default:
                return null;
        }
    }

    /// <summary>"1990", "1 990,50", "1,990.50", "1.990,50", "-5": the separator that comes last is the decimal one.</summary>
    internal static decimal? ParseNumber(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;

        Span<char> buffer = text.Length <= 64 ? stackalloc char[64] : new char[text.Length];
        int length = 0, dots = 0, commas = 0, lastDot = -1, lastComma = -1;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c) || c == '\'' || c == '’') continue; // 1 990, 1'990, U+00A0, U+202F
            if (c == '.') { dots++; lastDot = length; }
            else if (c == ',') { commas++; lastComma = length; }
            else if (!char.IsAsciiDigit(c) && !(length == 0 && c is '-' or '+')) return null;
            buffer[length++] = c;
        }

        // the decimal separator, or -1 when there is none
        int point;
        if (dots > 0 && commas > 0) point = Math.Max(lastDot, lastComma);
        else if (commas == 1) point = length - lastComma - 1 == 3 ? -1 : lastComma;  // "1,990" is a thousand
        else if (dots == 1) point = lastDot;
        else point = -1;                                                         // "1,000,000", "1.000.000"

        int written = 0;
        for (int i = 0; i < length; i++)
        {
            char c = buffer[i];
            if (c is '.' or ',')
            {
                if (i != point) continue;
                c = '.';
            }
            buffer[written++] = c;
        }
        return decimal.TryParse(buffer[..written], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    private string? Url(JsonElement value)
    {
        string? url = value.ValueKind switch
        {
            JsonValueKind.String => Text(value),
            JsonValueKind.Object => ObjectUrl(value),
            JsonValueKind.Array => FirstUrl(value),
            _ => null,
        };
        return url == null ? null : Resolve(url);

        string? ObjectUrl(JsonElement item)
        {
            // {"@id":"#primaryimage"}: the address of the ImageObject with that id, not the id itself
            if (IsReference(item) && IdOf(item) is { } id && Owner?.FindById(id) is { } target) item = target.Value;
            foreach (var name in (ReadOnlySpan<string>)["url", "contentUrl", "@id"])
            {
                if (item.TryGetProperty(name, out var inner) && Text(inner) is { } found) return found;
            }
            return null;
        }

        string? FirstUrl(JsonElement array)
        {
            foreach (var item in array.EnumerateArray())
            {
                string? found = item.ValueKind switch
                {
                    JsonValueKind.String => Text(item),
                    JsonValueKind.Object => ObjectUrl(item),
                    _ => null,
                };
                if (found != null) return found;
            }
            return null;
        }
    }

    private string Resolve(string url)
    {
        if (Owner?.PageUri is not { } baseUri) return url;
        if (Uri.TryCreate(url, UriKind.Absolute, out var absolute) && !absolute.IsFile) return url;
        return Uri.TryCreate(baseUri, url, out var combined) ? combined.ToString() : url;
    }

    // ----- types and ids -----

    internal static string ShortType(string type)
    {
        type = type.Trim();
        foreach (var prefix in SchemaPrefixes)
        {
            if (type.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return type[prefix.Length..];
        }
        return type;
    }

    private static IReadOnlyList<string> TypesOf(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("@type", out var type)) return [];
        if (type.ValueKind == JsonValueKind.String)
        {
            return type.GetString() is { Length: > 0 } one && ShortType(one) is { Length: > 0 } shortType ? [shortType] : [];
        }
        if (type.ValueKind != JsonValueKind.Array) return [];

        var list = new List<string>();
        foreach (var item in type.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } one && ShortType(one) is { Length: > 0 } shortType)
            {
                list.Add(shortType);
            }
        }
        return list;
    }

    /// <summary>Whether the object has the type (given short); compared without the prefix and the case.</summary>
    internal static bool HasType(JsonElement value, string type)
    {
        if (!value.TryGetProperty("@type", out var types)) return false;
        if (types.ValueKind == JsonValueKind.String) return Same(types);
        if (types.ValueKind != JsonValueKind.Array) return false;
        foreach (var item in types.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && Same(item)) return true;
        }
        return false;

        bool Same(JsonElement t) => t.GetString() is { } s && string.Equals(ShortType(s), type, StringComparison.OrdinalIgnoreCase);
    }

    internal static string? IdOf(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.Object && value.TryGetProperty("@id", out var id) && id.ValueKind == JsonValueKind.String
            && id.GetString() is { } text && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()
            : null;
    }

    /// <summary>An object that only points to an item: <c>{"@id":"#product"}</c>.</summary>
    internal static bool IsReference(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) return false;
        bool id = false;
        foreach (var property in value.EnumerateObject())
        {
            if (property.Name == "@id") id = true;
            else return false;
        }
        return id;
    }
}
