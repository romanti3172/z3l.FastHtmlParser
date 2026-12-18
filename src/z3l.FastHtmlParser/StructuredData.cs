using System.Text.Json;

namespace z3l.FastHtmlParser;

/// <summary>
/// The structured data of a page (schema.org and the like): the items it describes, such as a product with its
/// offers, a breadcrumb list, an article or an organization, as <c>JsonLd()</c> read them.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Items"/> are the items at the top of the blocks: an array and a <c>"@graph"</c> are opened, so a
/// page with <c>{"@graph":[{"@type":"WebPage"},{"@type":"Product"}]}</c> gives two items. The items inside them
/// (the offers of a product, its brand) are read with <see cref="StructuredItem.GetItems"/> or found anywhere with
/// <see cref="FindAll"/>.
/// </para>
/// <para>
/// A block that is not JSON even after the usual mistakes are put right (raw line breaks and <c>\'</c> in strings,
/// trailing commas and semicolons, comments, CDATA, several objects one after another) is left out and named in
/// <see cref="Errors"/>; nothing is thrown.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var data = new HtmlParser(html, url).JsonLd();
/// if (data.Find("Product") is { } product)
/// {
///     var offer = product.GetItem("offers");
///     Console.WriteLine($"{product.GetString("name")}: {offer?.GetDecimal("price")} {offer?.GetString("priceCurrency")}");
/// }
/// foreach (var crumb in data.Find("BreadcrumbList")?.GetItems("itemListElement") ?? [])
/// {
///     Console.WriteLine(crumb.GetString("name") ?? crumb.GetItem("item")?.GetString("name"));
/// }
/// </code>
/// </example>
public sealed class StructuredData
{
    private const int MaxDepth = 64;
    private Dictionary<string, StructuredItem>? _ids;

    internal StructuredData(IReadOnlyList<StructuredItem> items, IReadOnlyList<StructuredDataError> errors, Uri? pageUri)
    {
        Items = items;
        Errors = errors;
        PageUri = pageUri;
        foreach (var item in items) item.Owner = this;
    }

    /// <summary>No items and no errors: what a null document gives.</summary>
    public static StructuredData Empty { get; } = new([], [], null);

    /// <summary>The items at the top of the blocks, in the order of the page.</summary>
    public IReadOnlyList<StructuredItem> Items { get; }

    /// <summary>The blocks that could not be read.</summary>
    public IReadOnlyList<StructuredDataError> Errors { get; }

    internal Uri? PageUri { get; }

    /// <summary>
    /// Every item of the type, at the top or inside another one (a <c>Product</c> in the <c>mainEntity</c> of a
    /// <c>WebPage</c>, the <c>Offer</c> items of a product), in the order of the page. The type is compared without
    /// the schema.org prefix and the case: <c>"product"</c> finds <c>"https://schema.org/Product"</c>, but not
    /// <c>"ProductGroup"</c>.
    /// </summary>
    public IReadOnlyList<StructuredItem> FindAll(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        type = StructuredItem.ShortType(type);
        var found = new List<StructuredItem>();
        foreach (var item in Items)
        {
            Walk(item.Value, item, 0, found, type);
        }
        return found;
    }

    /// <summary>The first item of the type, at the top or inside another one; null when there is none. See <see cref="FindAll"/>.</summary>
    public StructuredItem? Find(string type) => FindAll(type).FirstOrDefault();

    /// <summary>
    /// The item with this <c>"@id"</c>, at the top or inside another one, as it is written (no address is made
    /// absolute). A reference (an object with only <c>"@id"</c>) does not count. Null when there is none.
    /// </summary>
    public StructuredItem? FindById(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (_ids == null)
        {
            var ids = new Dictionary<string, StructuredItem>(StringComparer.Ordinal);
            foreach (var item in Items)
            {
                Index(item.Value, item, 0, ids);
            }
            _ids = ids;
        }
        return _ids.GetValueOrDefault(id);
    }

    private static void Walk(JsonElement element, StructuredItem top, int depth, List<StructuredItem> found, string type)
    {
        if (depth > MaxDepth) return;
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var value in element.EnumerateArray()) Walk(value, top, depth + 1, found, type);
            return;
        }
        if (element.ValueKind != JsonValueKind.Object) return;

        if (StructuredItem.HasType(element, type))
        {
            found.Add(depth == 0 ? top : top.Nested(element));
        }
        foreach (var property in element.EnumerateObject())
        {
            if (Skipped(property.Name)) continue;
            Walk(property.Value, top, depth + 1, found, type);
        }
    }

    private static void Index(JsonElement element, StructuredItem top, int depth, Dictionary<string, StructuredItem> ids)
    {
        if (depth > MaxDepth) return;
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var value in element.EnumerateArray()) Index(value, top, depth + 1, ids);
            return;
        }
        if (element.ValueKind != JsonValueKind.Object) return;

        if (StructuredItem.IdOf(element) is { } id && !StructuredItem.IsReference(element))
        {
            ids.TryAdd(id, depth == 0 ? top : top.Nested(element));
        }
        foreach (var property in element.EnumerateObject())
        {
            if (Skipped(property.Name)) continue;
            Index(property.Value, top, depth + 1, ids);
        }
    }

    // "@graph" was opened into items of its own; "@context" holds no items
    private static bool Skipped(string name) => name is "@context" or "@graph";
}
