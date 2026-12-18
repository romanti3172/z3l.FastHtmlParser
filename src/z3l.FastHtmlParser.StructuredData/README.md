# z3l.FastHtmlParser.StructuredData

Fast JSON-LD reader for .NET 9, .NET 10 and .NET 11: the schema.org structured data of a page (products with their
offers and prices, breadcrumbs, articles, organizations, reviews, recipes…) as items with typed getters, read the way
sites actually write it.

**Website:** https://fasthtmlparser.com · **Source:** https://github.com/romanti3172/z3l.FastHtmlParser

12–50x faster than finding the blocks with AngleSharp or HtmlAgilityPack and parsing them with
System.Text.Json, with 30–200x less memory.

| JSON-LD of a page: HTML → JSON of its blocks | z3l.FastHtmlParser | AngleSharp + System.Text.Json | HtmlAgilityPack + System.Text.Json |
|---|---:|---:|---:|
| BBC News, 384 KB | **247 μs**, 65 KB | 5,214 μs (21x), 2,979 KB (46x) | 3,055 μs (12x), 2,576 KB (39x) |
| Nike product page, 816 KB | **417 μs**, 127 KB | 9,465 μs (23x), 5,469 KB (43x) | 6,008 μs (14x), 4,303 KB (34x) |
| New York Times, 945 KB | **269 μs**, 51 KB | 7,198 μs (27x), 5,157 KB (100x) | 4,005 μs (15x), 1,749 KB (34x) |
| Wikipedia, 1.0 MB | **1,196 μs**, 341 KB | 32,879 μs (27x), 11,635 KB (34x) | 59,760 μs (50x), 15,434 KB (45x) |
| The Guardian, 1.1 MB | **359 μs**, 49 KB | 9,185 μs (26x), 9,735 KB (199x) | 4,650 μs (13x), 1,871 KB (38x) |

.NET 10, Ryzen 7 3800X; `JsonLdBenchmarks` in
[benchmarks](https://github.com/romanti3172/z3l.FastHtmlParser/tree/main/benchmarks). The others only find the blocks
and parse them; `JsonLd()` also repairs, opens `"@graph"` and makes the items.

## Install

```
dotnet add package z3l.FastHtmlParser.StructuredData
```

## Use

```csharp
using z3l.FastHtmlParser;

var data = StructuredDataReader.JsonLd(html, "https://shop.example.com/p/1");

if (data.Find("Product") is { } product)          // at the top, in "@graph" or inside a WebPage
{
    var offer = product.GetItem("offers");
    Console.WriteLine(product.GetString("name"));
    Console.WriteLine(offer?.GetDecimal("price"));                 // 1990 and "1990" alike, "1 990,50" too
    Console.WriteLine(offer?.GetString("priceCurrency"));
    Console.WriteLine(product.GetItem("brand")?.GetString("name") ?? product.GetString("brand"));
    foreach (var image in product.GetUrls("image")) Console.WriteLine(image);   // absolute with the page URL
}

foreach (var crumb in data.Find("BreadcrumbList")?.GetItems("itemListElement") ?? [])
{
    Console.WriteLine(crumb.GetString("name") ?? crumb.GetItem("item")?.GetString("name"));
}

foreach (var error in data.Errors) Console.WriteLine(error);       // blocks that are not JSON even after repairs
```

With the parser at hand, the same is `new HtmlParser(html, url).JsonLd()`.

## What you get

- `Items`: the items at the top of the `<script type="application/ld+json">` blocks, in the order of the page;
  arrays and `"@graph"` are opened.
- `Find(type)`, `FindAll(type)`: items of a type at any depth (the `Product` variants of a `ProductGroup`, the
  `Offer` of a product). The type is compared without the schema.org prefix and the case.
- `FindById(id)`, and `GetItems` follows `{"@id": ...}` references: a Yoast `WebPage` gives its `BreadcrumbList`.
- `StructuredItem`: `Types`, `Id`, `Value` (the `JsonElement`, no need to dispose), and getters that take the
  different ways sites write one thing: `GetString` (entities decoded, numbers as written, the first of an array),
  `GetStrings`, `GetDecimal`, `GetUrl` / `GetUrls` (strings or `ImageObject`, made absolute), `GetItem` / `GetItems`.
- Blocks are read as they are first; when that fails, the usual mistakes are put right: raw line breaks and tabs in
  strings, `\'` and other bad escapes, trailing commas and semicolons, comments, CDATA and `<!-- -->`, several
  objects in one block, a block escaped as HTML. What still is not JSON goes to `Errors`; nothing is thrown.

The item model is that of JSON-LD whatever the source, so microdata and Open Graph, which come next as methods of
their own, will give items of the same form.
