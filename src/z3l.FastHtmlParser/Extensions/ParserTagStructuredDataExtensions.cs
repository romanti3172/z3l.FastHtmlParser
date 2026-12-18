using z3l.FastHtmlParser.Core.JsonLd;

namespace z3l.FastHtmlParser;

/// <summary>
/// The structured data of a page (schema.org): the products, offers, breadcrumbs, articles, organizations… it
/// describes for search engines.
/// </summary>
/// <remarks>
/// Each source has a call of its own that gives only its items, all in one form (<see cref="StructuredItem"/>).
/// This version reads JSON-LD; microdata and Open Graph will come as calls next to it.
/// Give the document the URL of the page (<c>new HtmlParser(html, url)</c>) to get absolute addresses from
/// <see cref="StructuredItem.GetUrl"/>.
/// </remarks>
/// <example>
/// <code>
/// var data = new HtmlParser(html, "https://shop.example.com/p/1").JsonLd();
/// foreach (var product in data.FindAll("Product"))
/// {
///     var offer = product.GetItem("offers");
///     Console.WriteLine($"{product.GetString("name")}: {offer?.GetDecimal("price")} {offer?.GetString("priceCurrency")}, {product.GetUrl("image")}");
/// }
/// </code>
/// </example>
public static class ParserTagStructuredDataExtensions
{
    /// <summary>
    /// The JSON-LD of the page: the items of its <c>&lt;script type="application/ld+json"&gt;</c> blocks, with the
    /// blocks that could not be read in <see cref="StructuredData.Errors"/>. Empty for a null document.
    /// </summary>
    public static StructuredData JsonLd(this HtmlParser? document)
    {
        return document == null ? StructuredData.Empty : JsonLdReader.Read(document);
    }
}
