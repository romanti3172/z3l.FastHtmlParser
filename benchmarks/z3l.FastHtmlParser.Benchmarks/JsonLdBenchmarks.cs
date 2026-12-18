using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;
using BenchmarkDotNet.Attributes;

namespace z3l.FastHtmlParser.Benchmarks;

/// <summary>
/// The JSON-LD of a page: from the HTML string to the JSON of its <c>&lt;script type="application/ld+json"&gt;</c>
/// blocks, kept after the call. The others find the blocks with their own parser (or a regular expression, as is often
/// done) and read them with System.Text.Json; they only trim the block and take off CDATA, with no other repairs and
/// no items out of "@graph", so they do less than <c>JsonLd()</c>.
/// </summary>
/// <remarks>
/// The pages are saved in benchmarks/local with names that start with "jsonld-" (third-party content, not in the
/// repository): product and news pages, and test pages of Mozilla Readability with JSON-LD. Without them the books
/// page with a product block stands in.
/// </remarks>
[MemoryDiagnoser]
public partial class JsonLdBenchmarks
{
    private const string Url = "https://example.com/p/1";
    private string _html = "";

    [ParamsSource(nameof(Pages))]
    public string Page { get; set; } = "";

    public static IEnumerable<string> Pages => Corpus.LocalPages("jsonld-") is var local && local.Any() ? local : [Corpus.Books + " + JSON-LD"];

    [GlobalSetup]
    public void Setup()
    {
        _html = Page.EndsWith(" + JSON-LD")
            ? Corpus.Get(Corpus.Books).Replace("</head>", """<script type="application/ld+json">{"@context":"https://schema.org","@type":"Product","name":"A Light in the Attic","offers":{"@type":"Offer","price":"51.77","priceCurrency":"GBP"}}</script></head>""")
            : Corpus.Get(Page);

        // all have to read the same blocks: an error is not a faster result
        var data = new HtmlParser(_html, Url).JsonLd();
        int blocks = data.Items.Select(i => i.Position).Distinct().Count();
        int[] theirs = [AngleSharp().Count, HtmlAgilityPack().Count, Regex().Count];
        if (data.Errors.Count > 0 || blocks == 0 || theirs.Any(n => n != blocks))
        {
            throw new InvalidOperationException($"{Page}: {blocks} blocks here ({data.Errors.Count} errors), {string.Join(" / ", theirs)} by the others");
        }
    }

    [Benchmark(Baseline = true)]
    public int FastHtmlParser()
    {
        return new HtmlParser(_html, Url).JsonLd().Items.Count;
    }

    [Benchmark]
    public List<JsonElement> AngleSharp()
    {
        var document = new global::AngleSharp.Html.Parser.HtmlParser().ParseDocument(_html);
        var values = new List<JsonElement>();
        foreach (var script in document.QuerySelectorAll("script[type='application/ld+json']"))
        {
            values.Add(Json(script.TextContent));
        }
        return values;
    }

    [Benchmark]
    public List<JsonElement> HtmlAgilityPack()
    {
        var document = new global::HtmlAgilityPack.HtmlDocument();
        document.LoadHtml(_html);
        var values = new List<JsonElement>();
        foreach (var script in document.DocumentNode.SelectNodes("//script[@type='application/ld+json']") ?? Enumerable.Empty<global::HtmlAgilityPack.HtmlNode>())
        {
            values.Add(Json(script.InnerHtml));
        }
        return values;
    }

    [Benchmark]
    public List<JsonElement> Regex()
    {
        var values = new List<JsonElement>();
        foreach (Match match in JsonLdScript().Matches(_html))
        {
            values.Add(Json(match.Groups[1].Value));
        }
        return values;
    }

    private static JsonElement Json(string text)
    {
        text = text.Trim();
        if (text.StartsWith("<![CDATA[")) text = text[9..];
        if (text.EndsWith("]]>")) text = text[..^3];
        using var json = JsonDocument.Parse(text);
        return json.RootElement.Clone();
    }

    [GeneratedRegex("""<script[^>]*\btype=["']application/ld\+json["'][^>]*>(.*?)</script>""", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex JsonLdScript();
}
