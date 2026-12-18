namespace z3l.FastHtmlParser;

/// <summary>
/// The structured data of a page (schema.org): the products, offers, breadcrumbs, articles, organizations… it
/// describes for search engines, read from its JSON-LD.
/// </summary>
/// <remarks>
/// The reader is a part of z3l.FastHtmlParser, which comes with this package; this is its entry point for a string of
/// HTML. With the parser at hand: <c>new HtmlParser(html, url).JsonLd()</c>. Microdata and Open Graph will come as
/// methods next to <see cref="JsonLd"/>, with items of the same form.
/// </remarks>
/// <example>
/// <code>
/// var data = StructuredDataReader.JsonLd(html, "https://shop.example.com/p/1");
/// if (data.Find("Product") is { } product)
/// {
///     var offer = product.GetItem("offers");
///     Console.WriteLine($"{product.GetString("name")}: {offer?.GetDecimal("price")} {offer?.GetString("priceCurrency")}");
///     Console.WriteLine(product.GetItem("brand")?.GetString("name") ?? product.GetString("brand"));
///     foreach (var image in product.GetUrls("image")) Console.WriteLine(image);
/// }
/// </code>
/// </example>
public static class StructuredDataReader
{
    /// <summary>
    /// The JSON-LD of the page: the items of its <c>&lt;script type="application/ld+json"&gt;</c> blocks, with the
    /// blocks that could not be read in <see cref="StructuredData.Errors"/>. Empty for null or empty HTML.
    /// </summary>
    /// <param name="html">The page.</param>
    /// <param name="url">The address of the page: with it <see cref="StructuredItem.GetUrl"/> gives absolute addresses.</param>
    public static StructuredData JsonLd(string? html, string? url = null)
    {
        if (string.IsNullOrEmpty(html)) return StructuredData.Empty;
        using var document = new HtmlParser(html, url); // the items keep nothing of it
        return document.JsonLd();
    }
}
