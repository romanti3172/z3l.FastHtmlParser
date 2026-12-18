namespace z3l.FastHtmlParser;

/// <summary>Where on the page a <see cref="StructuredItem"/> was written.</summary>
/// <remarks>
/// Every source gives its items in one form, that of JSON-LD (see <see cref="StructuredItem.Value"/>), so code that
/// reads them does not depend on the source. This version reads JSON-LD; microdata and Open Graph come later with
/// calls of their own, and <c>JsonLd()</c> keeps giving JSON-LD only.
/// </remarks>
public enum StructuredDataSource
{
    /// <summary>A <c>&lt;script type="application/ld+json"&gt;</c> block.</summary>
    JsonLd,

    /// <summary>Microdata: <c>itemscope</c>, <c>itemtype</c> and <c>itemprop</c> attributes. Not read yet.</summary>
    Microdata,

    /// <summary>Open Graph and the like: <c>&lt;meta property="og:..."&gt;</c> tags. Not read yet.</summary>
    OpenGraph,
}
