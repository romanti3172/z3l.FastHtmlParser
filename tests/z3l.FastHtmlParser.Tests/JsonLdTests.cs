using System.Diagnostics;
using System.Text.Json;

namespace z3l.FastHtmlParser.Tests;

/// <summary>
/// <c>JsonLd()</c> and the item model: the blocks of a page as the shops write them (the samples are cut from pages
/// that the price engine read), the mistakes in them that are put right, and the getters.
/// </summary>
[TestClass]
public sealed class JsonLdTests
{
    private static StructuredData Read(string html, string? url = null) => new HtmlParser(html, url).JsonLd();

    private static string Page(params string[] blocks) =>
        "<html><head>" + string.Concat(blocks.Select(b => $"<script type=\"application/ld+json\">{b}</script>")) + "</head><body></body></html>";

    // ----- what the shops write -----

    [TestMethod]
    public void LoneSurrogateEscapes_AreReplacementChars_NotExceptions()
    {
        const string block = """{"@type":"Product","@id":"#p\ud800","name":"a\ud800b\uDC00c","emoji":"\ud83d\ude00","text":"\\ud800","x\ud800":"\ud800","brand":{"@type":"Brand","name":"\udbff"}}""";
        var data = Read(Page(block));

        Assert.AreEqual(0, data.Errors.Count);
        var product = data.Items.Single();
        Assert.AreEqual("a\uFFFDb\uFFFDc", product.GetString("name"));
        Assert.AreEqual("\U0001F600", product.GetString("emoji"));   // a pair stays a pair
        Assert.AreEqual("\\ud800", product.GetString("text"));      // an escaped backslash: no escape at all
        Assert.AreEqual("\uFFFD", product.GetString("x\uFFFD"));
        Assert.AreEqual("#p\uFFFD", product.Id);
        Assert.AreEqual("\uFFFD", product.GetItem("brand")!.GetString("name"));
        Assert.AreEqual("a\uFFFDb\uFFFDc", product.Value.GetProperty("name").GetString());
        Assert.IsTrue(product.Value.EnumerateObject().Any(p => p.Name == "x\uFFFD"));

        var article = new HtmlParser("<html><head><title>T</title>" + "<script type=\"application/ld+json\">" +
            """{"@type":"NewsArticle","headline":"H\ud800","author":{"@type":"Person","name":"J\udc00"}}""" + "</script></head><body><p>"
            + string.Concat(Enumerable.Repeat("Some words of the story. ", 40)) + "</p></body></html>").Article();
        Assert.IsNotNull(article);
        Assert.AreEqual("J\uFFFD", article.Byline);
    }

    [TestMethod]
    [DataRow("""{"a":"\ud800"}""", """{"a":"\uFFFD"}""")]
    [DataRow("""{"a":"\ud800\ud800\udc00"}""", """{"a":"\uFFFD\ud800\udc00"}""")]
    [DataRow("""{"a":"\\\ud800"}""", """{"a":"\\\uFFFD"}""")]
    [DataRow("""{"a":"\ud80"}""", null)]
    [DataRow("""{"a":"\ud83d\ude00"}""", null)]
    public void ReplaceLoneSurrogateEscapes(string text, string? expected)
    {
        Assert.AreEqual(expected, z3l.FastHtmlParser.Core.JsonLd.JsonLdReader.ReplaceLoneSurrogateEscapes(text));
    }

    [TestMethod]
    public void Product_WithAnOffer()
    {
        var data = Read(Page("""{"@context":"https://schema.org","@type":"Product","name":"X","offers":{"@type":"Offer","price":"21699","priceCurrency":"RUB"}}"""));

        Assert.AreEqual(1, data.Items.Count);
        Assert.AreEqual(0, data.Errors.Count);
        var product = data.Items[0];
        Assert.AreEqual(StructuredDataSource.JsonLd, product.Source);
        CollectionAssert.AreEqual(new[] { "Product" }, product.Types.ToArray());
        Assert.IsTrue(product.Is("Product"));
        Assert.IsTrue(product.Is("product"));
        Assert.IsTrue(product.Is("https://schema.org/Product"));
        Assert.IsFalse(product.Is("Offer"));
        Assert.AreEqual("X", product.GetString("name"));

        var offer = product.GetItem("offers")!;
        Assert.IsTrue(offer.Is("Offer"));
        Assert.AreEqual(21699m, offer.GetDecimal("price"));
        Assert.AreEqual("21699", offer.GetString("price"));
        Assert.AreEqual("RUB", offer.GetString("priceCurrency"));
        Assert.AreSame(product, data.Find("Product"));
        Assert.AreEqual(21699m, data.Find("Offer")!.GetDecimal("price"));
    }

    [TestMethod]
    public void Graph_IsOpened_M_Video()
    {
        var data = Read(Page("""
            {"@context":"https://schema.org/","@graph":[{"@type":"BreadcrumbList","itemListElement":[{"@type":"ListItem","position":1,"name":"Главная","item":"https://www.mvideo.ru/"}]},
            {"@type":"Product","name":"Смартфон Apple iPhone 16 128GB Black (без RuStore)","sku":"30074323","brand":{"@type":"Brand","name":"Apple"},
            "offers":{"@type":"Offer","url":"https://www.mvideo.ru/products/30074323","price":69999,"priceCurrency":"RUB","availability":"https://schema.org/InStock"}}]}
            """));

        CollectionAssert.AreEqual(new[] { "BreadcrumbList", "Product" }, data.Items.Select(i => i.Types[0]).ToArray());
        var product = data.Find("Product")!;
        Assert.AreEqual("Apple", product.GetItem("brand")!.GetString("name"));
        Assert.AreEqual("30074323", product.GetString("sku"));
        Assert.AreEqual(69999m, product.GetItem("offers")!.GetDecimal("price"));
        Assert.AreEqual("69999", product.GetItem("offers")!.GetString("price"));
        Assert.AreEqual("https://schema.org/InStock", product.GetItem("offers")!.GetString("availability"));
        Assert.AreEqual("Главная", data.Find("ListItem")!.GetString("name"));
    }

    [TestMethod]
    public void ArrayAtTheTop_AndVariants_Nike()
    {
        var data = Read(Page("""
            [{"@context":"https://schema.org","@type":"ProductGroup","@id":"https://www.nike.com/t/air-force-1#group","name":"Air Force 1 Low Men's Shoes","productGroupID":"XVPIszaq",
            "hasVariant":[{"@type":"Product","name":"Size 6","size":"6","offers":{"@type":"Offer","price":73.97,"priceCurrency":"USD"}},
            {"@type":"Product","name":"Size 6.5","size":"6.5","offers":{"@type":"Offer","price":"73.97","priceCurrency":"USD","availability":"https://schema.org/OutOfStock"}}]}]
            """));

        Assert.AreEqual(1, data.Items.Count);
        Assert.AreEqual("https://www.nike.com/t/air-force-1#group", data.Items[0].Id);
        Assert.IsFalse(data.Items[0].Is("Product"));

        var variants = data.FindAll("Product");
        Assert.AreEqual(2, variants.Count);
        CollectionAssert.AreEqual(new[] { "6", "6.5" }, variants.Select(v => v.GetString("size")).ToArray());
        Assert.AreEqual(73.97m, variants[0].GetItem("offers")!.GetDecimal("price"));
        Assert.AreEqual(73.97m, variants[1].GetItem("offers")!.GetDecimal("price"));
        Assert.AreEqual(2, data.Items[0].GetItems("hasVariant").Count);
        Assert.AreSame(data.Items[0], data.FindById("https://www.nike.com/t/air-force-1#group"));
    }

    [TestMethod]
    public void TrailingCommaAfterTheBlock_Kaspi()
    {
        var data = Read("""
            <script type="application/ld+json">
            {"@context":"https://schema.org","@type":"BreadcrumbList","itemListElement":[
            {"@type":"ListItem","position":1,"item":{"@id":"https://kaspi.kz/shop/","name":"Kaspi Магазин"}},
            {"@type":"ListItem","position":2,"item":{"@id":"https://kaspi.kz/shop/c/smartphones%20and%20gadgets","name":"Телефоны и гаджеты"}},
            {"@type":"ListItem","position":3,"item":{"@id":"https://kaspi.kz/shop/c/smartphones","name":"Смартфоны"}}]},
            </script>
            """);

        Assert.AreEqual(0, data.Errors.Count);
        var crumbs = data.Find("BreadcrumbList")!.GetItems("itemListElement");
        // "item" has a name of its own: a crumb, not a reference to follow
        CollectionAssert.AreEqual(new[] { "Kaspi Магазин", "Телефоны и гаджеты", "Смартфоны" }, crumbs.Select(c => c.GetItem("item")!.GetString("name")).ToArray());
        CollectionAssert.AreEqual(new[] { "1", "2", "3" }, crumbs.Select(c => c.GetString("position")).ToArray());
        Assert.AreEqual("https://kaspi.kz/shop/c/smartphones", crumbs[2].GetUrl("item"));
    }

    [TestMethod]
    public void RelativeAddresses_AreMadeAbsolute()
    {
        const string block = """
            {"@context":"https://schema.org","@type":"BreadcrumbList","itemListElement":[
            {"@type":"ListItem","position":1,"name":"Главная","item":"/"},
            {"@type":"ListItem","position":2,"name":"Электроника","item":"/c/el"},
            {"@type":"ListItem","position":3,"item":{"@id":"/c/phones","name":"Смартфоны"}}]}
            """;
        var crumbs = Read(Page(block), "https://shop.example.com/p/iphone-16").Find("BreadcrumbList")!.GetItems("itemListElement");
        CollectionAssert.AreEqual(new[] { "https://shop.example.com/", "https://shop.example.com/c/el", "https://shop.example.com/c/phones" },
            crumbs.Select(c => c.GetUrl("item")).ToArray());

        // without the address of the page they stay as written
        crumbs = Read(Page(block)).Find("BreadcrumbList")!.GetItems("itemListElement");
        Assert.AreEqual("/c/el", crumbs[1].GetUrl("item"));
    }

    [TestMethod]
    public void Images_AsStringsArraysAndObjects()
    {
        var product = Read(Page("""
            {"@type":"Product","name":"x",
             "image":["/i/1.jpg",{"@type":"ImageObject","url":"https://cdn.example.com/2.jpg"},{"@type":"ImageObject","contentUrl":"3.jpg"}],
             "logo":{"@type":"ImageObject","url":"/logo.png"}}
            """), "https://example.com/p/1").Items[0];

        Assert.AreEqual("https://example.com/i/1.jpg", product.GetUrl("image"));
        CollectionAssert.AreEqual(new[] { "https://example.com/i/1.jpg", "https://cdn.example.com/2.jpg", "https://example.com/p/3.jpg" }, product.GetUrls("image").ToArray());
        Assert.AreEqual("https://example.com/logo.png", product.GetUrl("logo"));
        Assert.IsNull(product.GetUrl("video"));
        Assert.AreEqual(0, product.GetUrls("video").Count);
    }

    [TestMethod]
    public void HtmlEntities_InStrings_AreDecoded()
    {
        var product = Read(Page("""{"@type":"Product","name":"Сметана 15%, 250&nbsp;г","brand":"Tom &amp; Jerry","description":"AT&T  "}""")).Items[0];

        Assert.AreEqual("Сметана 15%, 250 г", product.GetString("name"));
        Assert.AreEqual("Tom & Jerry", product.GetString("brand"));
        Assert.AreEqual("AT&T", product.GetString("description"));
        // the value itself is as the page wrote it
        Assert.AreEqual("Tom &amp; Jerry", product.Value.GetProperty("brand").GetString());
    }

    [TestMethod]
    public void References_ById_AreFollowed_Yoast()
    {
        var data = Read(Page("""
            {"@context":"https://schema.org","@graph":[
             {"@type":"WebPage","@id":"https://example.com/p/#webpage","name":"Page","breadcrumb":{"@id":"https://example.com/p/#breadcrumb"},"isPartOf":{"@id":"https://example.com/#website"}},
             {"@type":"BreadcrumbList","@id":"https://example.com/p/#breadcrumb","itemListElement":[{"@type":"ListItem","position":1,"name":"Home"}]},
             {"@type":"WebSite","@id":"https://example.com/#website","name":"Example","publisher":{"@id":"https://example.com/#org"}},
             {"@type":"Organization","@id":"https://example.com/#org","name":"Example Inc.","logo":{"@type":"ImageObject","@id":"https://example.com/#logo","url":"https://example.com/logo.png"}}]}
            """));

        var page = data.Find("WebPage")!;
        Assert.AreSame(data.Find("BreadcrumbList"), page.GetItem("breadcrumb"));
        Assert.AreEqual("Example Inc.", page.GetItem("isPartOf")!.GetItem("publisher")!.GetString("name"));
        // an id that is nowhere on the page: the reference itself
        var missing = Read(Page("""{"@type":"WebPage","breadcrumb":{"@id":"#none"}}""")).Items[0].GetItem("breadcrumb")!;
        Assert.AreEqual("#none", missing.Id);
        Assert.AreEqual(0, missing.Types.Count);
        // nested items are found by id too; references are not items
        Assert.AreEqual("https://example.com/logo.png", data.FindById("https://example.com/#logo")!.GetUrl("url"));
        Assert.IsTrue(data.FindById("https://example.com/p/#breadcrumb")!.Is("BreadcrumbList"));
        Assert.IsNull(data.FindById("#none"));
    }

    [TestMethod]
    public void GetUrl_OfAReference_IsTheAddressOfTheItem()
    {
        var data = Read(Page("""
            {"@context":"https://schema.org","@graph":[
             {"@type":"Article","@id":"https://example.com/p/#article","image":{"@id":"https://example.com/p/#primaryimage"},"thumbnailUrl":"https://example.com/t.jpg"},
             {"@type":"ImageObject","@id":"https://example.com/p/#primaryimage","url":"https://example.com/photo.jpg","contentUrl":"https://example.com/photo.jpg"}]}
            """));

        var article = data.Find("Article")!;
        Assert.AreEqual("https://example.com/photo.jpg", article.GetUrl("image"));
        CollectionAssert.AreEqual(new[] { "https://example.com/photo.jpg" }, article.GetUrls("image").ToArray());
        // an id that is nowhere on the page: the id itself, as before
        Assert.AreEqual("https://example.com/#none", Read(Page("""{"@type":"Article","image":{"@id":"https://example.com/#none"}}""")).Items[0].GetUrl("image"));
    }

    [TestMethod]
    public void BlocksOfThePage_InOrder_WithPositions()
    {
        const string first = """<script type="application/ld+json">{"@type":"Organization","name":"A"}</script>""";
        const string second = """<script type="application/ld+json">[{"@type":"WebSite"},{"@type":"Product","name":"B"}]</script>""";
        string html = "<html><head><title>t</title>" + first + "<script>var x = {\"@type\":\"Product\"};</script>"
            + """<script type="application/json">{"@type":"Product"}</script></head><body><p>text</p>""" + second + "</body></html>";

        var data = Read(html);
        CollectionAssert.AreEqual(new[] { "Organization", "WebSite", "Product" }, data.Items.Select(i => i.Types[0]).ToArray());
        Assert.AreEqual(html.IndexOf(first, StringComparison.Ordinal), data.Items[0].Position);
        Assert.AreEqual(html.IndexOf(second, StringComparison.Ordinal), data.Items[1].Position);
        Assert.AreEqual(data.Items[1].Position, data.Items[2].Position);
    }

    [TestMethod]
    public void TypeAttribute_Variants()
    {
        foreach (var type in new[] { "application/ld+json", "APPLICATION/LD+JSON", " application/ld+json ", "application/ld+json; charset=utf-8" })
        {
            var data = Read($"<script type=\"{type}\">{{\"@type\":\"Thing\"}}</script>");
            Assert.AreEqual(1, data.Items.Count, type);
        }
        foreach (var type in new[] { "application/json", "text/javascript", "application/ld+json2", "" })
        {
            Assert.AreEqual(0, Read($"<script type=\"{type}\">{{\"@type\":\"Thing\"}}</script>").Items.Count, type);
        }
        Assert.AreEqual(0, Read("<script>{\"@type\":\"Thing\"}</script>").Items.Count);
    }

    [TestMethod]
    public void Types()
    {
        var item = Read(Page("""{"@type":["http://schema.org/Product","schema:Thing","https://example.com/vocab/Widget",""," "]}""")).Items[0];
        CollectionAssert.AreEqual(new[] { "Product", "Thing", "https://example.com/vocab/Widget" }, item.Types.ToArray());
        Assert.IsTrue(item.Is("thing"));
        Assert.AreEqual("Product, Thing, https://example.com/vocab/Widget", item.ToString());

        var untyped = Read(Page("""{"name":"no type"}""")).Items[0];
        Assert.AreEqual(0, untyped.Types.Count);
        Assert.AreEqual("no type", untyped.GetString("name"));

        // FindAll compares the whole type
        var data = Read(Page("""{"@type":"NewsArticle","author":{"@type":"Person","name":"A"}}"""));
        Assert.IsNull(data.Find("Article"));
        Assert.AreEqual("A", data.Find("person")!.GetString("name"));
    }

    [TestMethod]
    public void ContextOnly_IsNoItem()
    {
        var data = Read(Page("""{"@context":"https://schema.org"}""", """{"@context":"https://schema.org","@graph":[]}""", "[]", "{}", "42", "\"text\""));
        Assert.AreEqual(0, data.Items.Count);
        Assert.AreEqual(0, data.Errors.Count);
        Assert.AreEqual(0, Read("<script type=\"application/ld+json\"></script><script type=\"application/ld+json\">  </script>").Items.Count);
    }

    [TestMethod]
    public void GraphRoot_WithATypeOfItsOwn_IsAnItemToo()
    {
        var data = Read(Page("""{"@type":"WebPage","name":"page","@graph":[{"@type":"Product","name":"p"}]}"""));
        CollectionAssert.AreEqual(new[] { "WebPage", "Product" }, data.Items.Select(i => i.Types[0]).ToArray());
        Assert.AreEqual(1, data.FindAll("Product").Count, "the graph is not walked twice");
    }

    // ----- mistakes put right -----

    [TestMethod]
    public void RawLineBreaksAndTabs_InStrings()
    {
        var data = Read(Page("{\"@type\":\"Product\",\"name\":\"Line one\nline two\",\"description\":\"a\tb\r\nc\u0001\"}"));
        Assert.AreEqual(0, data.Errors.Count);
        Assert.AreEqual("Line one\nline two", data.Items[0].GetString("name"));
        Assert.AreEqual("a\tb\r\nc\u0001", data.Items[0].GetString("description"));
    }

    [TestMethod]
    public void BadEscapes_InStrings()
    {
        var item = Read(Page("""{"@type":"Product","name":"Men\'s shoes","sku":"A\B\x","ok":"A\"\\\/","half":"\u12"}""")).Items[0];
        Assert.AreEqual("Men's shoes", item.GetString("name"));
        Assert.AreEqual(@"A\B\x", item.GetString("sku"));
        Assert.AreEqual("A\"\\/", item.GetString("ok"));
        Assert.AreEqual(@"\u12", item.GetString("half"));
    }

    [TestMethod]
    public void Wrappers_CommentsAndTrailingCommas()
    {
        foreach (var block in new[]
        {
            """<![CDATA[{"@type":"Thing","name":"a"}]]>""",
            "//<![CDATA[\n{\"@type\":\"Thing\",\"name\":\"a\"}\n//]]>",
            """<!--{"@type":"Thing","name":"a"}-->""",
            """{"@type":"Thing","name":"a"};""",
            """ {"@type":"Thing","name":"a",} ; """,
            "/* made by a plugin */ {\"@type\":\"Thing\", // a comment\n  \"name\":\"a\"}",
            """[{"@type":"Thing","name":"a"},]""",
        })
        {
            var data = Read(Page(block));
            Assert.AreEqual(0, data.Errors.Count, block);
            Assert.AreEqual("a", data.Items.Single().GetString("name"), block);
        }
    }

    [TestMethod]
    public void SeveralObjects_InOneBlock()
    {
        foreach (var block in new[]
        {
            """{"@type":"Organization"}{"@type":"Product"}""",
            """{"@type":"Organization"} {"@type":"Product"}""",
            """{"@type":"Organization"},{"@type":"Product"}""",
            "{\"@type\":\"Organization\",\"name\":\"a\nb\"},\n{\"@type\":\"Product\"}",
        })
        {
            var data = Read(Page(block));
            Assert.AreEqual(0, data.Errors.Count, block);
            CollectionAssert.AreEqual(new[] { "Organization", "Product" }, data.Items.Select(i => i.Types[0]).ToArray(), block);
        }
    }

    [TestMethod]
    public void BlockEscapedAsHtml()
    {
        var data = Read(Page("""{&quot;@type&quot;:&quot;Product&quot;,&quot;name&quot;:&quot;Tom &amp;amp; Jerry&quot;}""", "{&#34;@type&#34;:&#34;Thing&#34;}"));
        Assert.AreEqual(0, data.Errors.Count);
        Assert.AreEqual("Tom & Jerry", data.Find("Product")!.GetString("name"));
        Assert.IsNotNull(data.Find("Thing"));

        // mangled beyond that (seen on a page of the Telegraph): an error
        Assert.AreEqual(1, Read(Page("{ & #34;@type&# 34;: & #34;Thing&# 34;}")).Errors.Count);
    }

    [TestMethod]
    public void BrokenBlock_IsAnError_AndTheOthersAreRead()
    {
        string html = Page("""{"@type":"Organization","name":"A"}""", """{"@type":"Product","name":"B" "price":1}""", "undefined", """{"@type":"Thing"}""");
        var data = Read(html);

        CollectionAssert.AreEqual(new[] { "Organization", "Thing" }, data.Items.Select(i => i.Types[0]).ToArray());
        Assert.AreEqual(2, data.Errors.Count);
        Assert.IsTrue(data.Errors.All(e => e.Source == StructuredDataSource.JsonLd && e.Message.Length > 0));
        var scripts = new List<int>();
        for (int i = html.IndexOf("<script", StringComparison.Ordinal); i >= 0; i = html.IndexOf("<script", i + 1, StringComparison.Ordinal)) scripts.Add(i);
        CollectionAssert.AreEqual(new[] { scripts[1], scripts[2] }, data.Errors.Select(e => e.Position).ToArray());
        StringAssert.StartsWith(data.Errors[0].ToString(), "JsonLd at ");

        // what was read before the mistake is kept
        data = Read(Page("""{"@type":"Organization"}{"@type":"Product" "name":"x"}"""));
        Assert.AreEqual("Organization", data.Items.Single().Types[0]);
        Assert.AreEqual(1, data.Errors.Count);
    }

    [TestMethod]
    public void HostileBlocks_DoNotThrowOrHang()
    {
        var stopwatch = Stopwatch.StartNew();
        var blocks = new[]
        {
            new string('[', 100_000),
            string.Concat(Enumerable.Repeat("{\"a\":", 70)) + "1" + new string('}', 70),
            "{\"a\":\"" + new string('\\', 99_999) + "\"}",
            "\"" + new string('x', 1_000_000),
            new string('{', 50_000) + new string('}', 50_000),
            string.Concat(Enumerable.Repeat("[", 7)) + "{\"@type\":\"Deep\"}" + string.Concat(Enumerable.Repeat("]", 7)),
        };
        var data = Read(Page(blocks));
        Assert.IsTrue(stopwatch.Elapsed < TimeSpan.FromSeconds(10), stopwatch.Elapsed.ToString());
        Assert.AreEqual("Deep", data.Items.Single().Types[0]);
        Assert.AreEqual(5, data.Errors.Count);

        // deep but legal: found within the limits, not walked past them
        var deep = Read(Page(string.Concat(Enumerable.Repeat("{\"a\":", 60)) + "{\"@type\":\"Thing\"}" + new string('}', 60)));
        Assert.AreEqual(0, deep.Errors.Count);
        Assert.AreEqual(1, deep.FindAll("Thing").Count);
    }

    // ----- values -----

    [TestMethod]
    public void Strings_FromAnyValue()
    {
        var item = Read(Page("""
            {"@type":"Thing","s":"  a  ","n":1.50,"t":true,"f":false,"z":null,"e":"","w":"   ","arr":["", "first", "second"],
             "nums":[1, "2", null, {"@value":"3"}, {"x":1}, [4]],"v":{"@value":"value","@language":"ru"},"o":{"name":"x"}}
            """)).Items[0];

        Assert.AreEqual("a", item.GetString("s"));
        Assert.AreEqual("1.50", item.GetString("n"));
        Assert.AreEqual("true", item.GetString("t"));
        Assert.AreEqual("false", item.GetString("f"));
        Assert.IsNull(item.GetString("z"));
        Assert.IsNull(item.GetString("e"));
        Assert.IsNull(item.GetString("w"));
        Assert.AreEqual("first", item.GetString("arr"));
        CollectionAssert.AreEqual(new[] { "first", "second" }, item.GetStrings("arr").ToArray());
        CollectionAssert.AreEqual(new[] { "1", "2", "3", "4" }, item.GetStrings("nums").ToArray());
        CollectionAssert.AreEqual(new[] { "a" }, item.GetStrings("s").ToArray());
        Assert.AreEqual(0, item.GetStrings("missing").Count);
        Assert.AreEqual("value", item.GetString("v"));
        Assert.IsNull(item.GetString("o"));
        Assert.IsNull(item.GetString("missing"));
        Assert.IsTrue(item.Has("z"));
        Assert.IsFalse(item.Has("missing"));
        Assert.AreEqual(0, item.GetItems("s").Count);
        Assert.AreEqual(1, item.GetItems("o").Count);
        Assert.AreEqual(2, item.GetItems("nums").Count);
        Assert.IsNull(item.GetItem("missing"));
    }

    [TestMethod]
    public void Numbers()
    {
        var item = Read(Page("""
            {"@type":"Offer","a":2599000,"b":"86.99","c":"1 990","d":"1 990,50","e":"1,990.50","f":"1.990,50","g":"1,990","h":"12,5",
             "i":"1,000,000","j":"1.000.000","k":"-5","l":"$86.99","m":"","n":"abc","o":["", "7"],"p":{"@value":"8.5"},"q":true,"r":"1'990","s":"+3","t":1e3,"u":"0.0"}
            """)).Items[0];

        Assert.AreEqual(2599000m, item.GetDecimal("a"));
        Assert.AreEqual(86.99m, item.GetDecimal("b"));
        Assert.AreEqual(1990m, item.GetDecimal("c"));
        Assert.AreEqual(1990.5m, item.GetDecimal("d"));
        Assert.AreEqual(1990.5m, item.GetDecimal("e"));
        Assert.AreEqual(1990.5m, item.GetDecimal("f"));
        Assert.AreEqual(1990m, item.GetDecimal("g"));
        Assert.AreEqual(12.5m, item.GetDecimal("h"));
        Assert.AreEqual(1000000m, item.GetDecimal("i"));
        Assert.AreEqual(1000000m, item.GetDecimal("j"));
        Assert.AreEqual(-5m, item.GetDecimal("k"));
        Assert.IsNull(item.GetDecimal("l"));
        Assert.IsNull(item.GetDecimal("m"));
        Assert.IsNull(item.GetDecimal("n"));
        Assert.AreEqual(7m, item.GetDecimal("o"));
        Assert.AreEqual(8.5m, item.GetDecimal("p"));
        Assert.IsNull(item.GetDecimal("q"));
        Assert.AreEqual(1990m, item.GetDecimal("r"));
        Assert.AreEqual(3m, item.GetDecimal("s"));
        Assert.AreEqual(1000m, item.GetDecimal("t"));
        Assert.AreEqual(0m, item.GetDecimal("u"));
        Assert.IsNull(item.GetDecimal("missing"));
    }

    // ----- the document and the package -----

    [TestMethod]
    public void NullDocument_IsEmpty()
    {
        var data = ((HtmlParser?)null).JsonLd();
        Assert.AreSame(StructuredData.Empty, data);
        Assert.AreEqual(0, data.Items.Count);
        Assert.AreEqual(0, data.Errors.Count);
        Assert.IsNull(data.Find("Product"));
        Assert.IsNull(data.FindById("x"));
        Assert.AreEqual(0, Read("").Items.Count);
        Assert.AreEqual(0, Read("<p>no data</p>").Items.Count);
    }

    [TestMethod]
    public void Package_IsJsonLdOfTheParsedPage()
    {
        const string url = "https://example.com/p/1";
        string html = Page("""{"@type":"Product","name":"X","image":"/1.jpg","offers":{"@type":"Offer","price":"10"}}""");

        var data = StructuredDataReader.JsonLd(html, url);
        var expected = new HtmlParser(html, url).JsonLd();
        Assert.AreEqual(expected.Items.Single().Value.GetRawText(), data.Items.Single().Value.GetRawText());
        Assert.AreEqual("https://example.com/1.jpg", data.Find("Product")!.GetUrl("image"));
        Assert.AreEqual(10m, data.Find("Offer")!.GetDecimal("price"));
        Assert.AreSame(StructuredData.Empty, StructuredDataReader.JsonLd(null));
        Assert.AreSame(StructuredData.Empty, StructuredDataReader.JsonLd(""));

        // the assembly is that one class
        var types = typeof(StructuredDataReader).Assembly.GetExportedTypes();
        CollectionAssert.AreEqual(new[] { typeof(StructuredDataReader) }, types);
    }

    [TestMethod]
    public void Items_OutliveTheDocument()
    {
        StructuredData data;
        using (var document = HtmlParser.Parse(Page("""{"@type":"Product","name":"kept"}""").AsMemory()))
        {
            data = document.JsonLd();
        }
        GC.Collect();
        Assert.AreEqual("kept", data.Items[0].GetString("name"));
        Assert.AreEqual(JsonValueKind.Object, data.Items[0].Value.ValueKind);
    }

    [TestMethod]
    public void NonAsciiAndSurrogates()
    {
        var item = Read(Page("{\"@type\":\"Thing\",\"name\":\"Ёлка 🎄 \\ud83c\\udf84\",\"bad\":\"\uD800x\"}")).Items[0];
        Assert.AreEqual("Ёлка 🎄 🎄", item.GetString("name"));
        Assert.AreEqual("�x", item.GetString("bad"));
    }

    [TestMethod]
    public void Fixtures_DoNotThrow()
    {
        foreach (var (path, url) in Fixtures.All)
        {
            var data = new HtmlParser(Fixtures.Read(path), url).JsonLd();
            foreach (var item in data.Items)
            {
                Assert.AreEqual(JsonValueKind.Object, item.Value.ValueKind, path);
            }
        }
    }
}
