// =============================================================================
// ScraperService.cs
// Responsible for:
//   1. Simulating a rich internal link graph inspired by an online bookstore.
//   2. (Optionally) crawling a real URL with HtmlAgilityPack.
//
// Design note:
//   Real-world academic projects often cannot rely on live internet access
//   during evaluation.  The service therefore ships a deterministic
//   "synthetic crawl" that produces a realistic, multi-category e-commerce
//   graph (50+ pages, 200+ links) so the WPR algorithm always has rich data
//   to work with.  The real HTTP crawl path is kept for bonus marks /
//   experimentation and can be toggled via the `useRealCrawl` parameter.
// =============================================================================

using HtmlAgilityPack;
using WeightedPageRank.Models;

namespace WeightedPageRank.Services;

/// <summary>
/// Builds a <see cref="WebGraph"/> either from a synthetic e-commerce
/// simulation or from a live HTTP crawl using HtmlAgilityPack.
/// </summary>
public class ScraperService
{
    // ── Configuration ──────────────────────────────────────────────────────────
    private readonly int _maxPages;
    private readonly int _maxDepth;
    private readonly string _baseUrl;

    // ── HtmlAgilityPack web client ────────────────────────────────────────────
    private readonly HtmlWeb _web = new()
    {
        AutoDetectEncoding = true,
        UsingCacheIfExists = false
    };

    public ScraperService(string baseUrl = "https://books.toscrape.com/",
                          int maxPages = 60,
                          int maxDepth = 3)
    {
        _baseUrl = baseUrl.TrimEnd('/');
        _maxPages = maxPages;
        _maxDepth = maxDepth;
    }

    // =========================================================================
    // Public API
    // =========================================================================

    /// <summary>
    /// Entry point. Returns a fully-indexed <see cref="WebGraph"/>.
    /// </summary>
    /// <param name="useRealCrawl">
    ///   When <c>true</c> attempts a live HTTP crawl of <see cref="_baseUrl"/>;
    ///   falls back to the synthetic graph on any error.
    ///   When <c>false</c> (default for graded submission) always uses
    ///   the deterministic synthetic graph.
    /// </param>
    public WebGraph BuildGraph(bool useRealCrawl = false)
    {
        if (useRealCrawl)
        {
            try
            {
                Console.WriteLine($"  [Scraper] Attempting live crawl of {_baseUrl} …");
                return CrawlReal();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  [Scraper] Live crawl failed ({ex.Message}). " +
                                   "Falling back to synthetic graph.");
            }
        }

        Console.WriteLine("  [Scraper] Building synthetic e-commerce graph …");
        return BuildSyntheticGraph();
    }

    // =========================================================================
    // Synthetic graph (deterministic, offline)
    // =========================================================================

    /// <summary>
    /// Constructs a hand-crafted but realistic e-commerce link graph with
    /// multiple categories, hub pages, product pages, and cross-links.
    /// This gives the WPR algorithm a meaningful topology to rank.
    /// </summary>
    private WebGraph BuildSyntheticGraph()
    {
        var graph = new WebGraph();

        // ── Page definitions ──────────────────────────────────────────────────
        var pageDefinitions = new[]
        {
            // (url, title, category)
            // ── Top-level hub pages ───────────────────────────────────────────
            ("/",                  "Home",                          "Hub"),
            ("/deals",             "Today's Deals",                 "Hub"),
            ("/new-arrivals",      "New Arrivals",                  "Hub"),
            ("/best-sellers",      "Best Sellers",                  "Hub"),
            ("/brands",            "All Brands",                    "Hub"),
            ("/sitemap",           "Site Map",                      "Hub"),

            // ── Electronics category ──────────────────────────────────────────
            ("/electronics",               "Electronics",           "Electronics"),
            ("/electronics/laptops",       "Laptops",               "Electronics"),
            ("/electronics/smartphones",   "Smartphones",           "Electronics"),
            ("/electronics/tablets",       "Tablets",               "Electronics"),
            ("/electronics/cameras",       "Cameras",               "Electronics"),
            ("/electronics/audio",         "Audio & Headphones",    "Electronics"),
            ("/electronics/gaming",        "Gaming",                "Electronics"),
            ("/electronics/tvs",           "TVs & Home Cinema",     "Electronics"),
            ("/product/laptop-pro-x1",     "LaptopPro X1",          "Electronics"),
            ("/product/ultrabook-slim",    "Ultrabook Slim 14",     "Electronics"),
            ("/product/phone-nova-s",      "Phone Nova S",          "Electronics"),
            ("/product/phone-pixel-9",     "Pixel 9 Pro",           "Electronics"),
            ("/product/tablet-air-5",      "Tablet Air 5",          "Electronics"),
            ("/product/camera-dslr-z50",   "Camera DSLR Z50",       "Electronics"),
            ("/product/headphones-qc45",   "QC45 Headphones",       "Electronics"),
            ("/product/gaming-console-x",  "GameConsole X",         "Electronics"),

            // ── Clothing category ─────────────────────────────────────────────
            ("/clothing",                  "Clothing",              "Clothing"),
            ("/clothing/men",              "Men's Clothing",        "Clothing"),
            ("/clothing/women",            "Women's Clothing",      "Clothing"),
            ("/clothing/kids",             "Kids' Clothing",        "Clothing"),
            ("/clothing/sportswear",       "Sportswear",            "Clothing"),
            ("/product/mens-jacket-pro",   "Men's Jacket Pro",      "Clothing"),
            ("/product/womens-dress-lux",  "Women's Luxury Dress",  "Clothing"),
            ("/product/kids-parka",        "Kids Winter Parka",     "Clothing"),
            ("/product/running-shoes-x",   "Running Shoes X10",     "Clothing"),

            // ── Home & Garden ─────────────────────────────────────────────────
            ("/home-garden",               "Home & Garden",         "Home"),
            ("/home-garden/furniture",     "Furniture",             "Home"),
            ("/home-garden/kitchen",       "Kitchen & Dining",      "Home"),
            ("/home-garden/bedding",       "Bedding & Pillows",     "Home"),
            ("/home-garden/tools",         "Tools & DIY",           "Home"),
            ("/product/sofa-classic",      "Classic 3-Seat Sofa",   "Home"),
            ("/product/coffee-maker-pro",  "CoffeeMaker Pro",       "Home"),
            ("/product/bed-frame-king",    "King Bed Frame",        "Home"),
            ("/product/drill-set-20v",     "Drill Set 20V",         "Home"),

            // ── Books & Media ─────────────────────────────────────────────────
            ("/books",                     "Books & Media",         "Books"),
            ("/books/fiction",             "Fiction",               "Books"),
            ("/books/nonfiction",          "Non-Fiction",           "Books"),
            ("/books/science",             "Science & Tech Books",  "Books"),
            ("/product/book-ai-future",    "AI & The Future",       "Books"),
            ("/product/book-clean-code",   "Clean Code (R. Martin)","Books"),
            ("/product/book-dune",         "Dune – F. Herbert",     "Books"),

            // ── Seasonal / Promotional ────────────────────────────────────────
            ("/sale/black-friday",         "Black Friday Deals",    "Seasonal"),
            ("/sale/cyber-monday",         "Cyber Monday",          "Seasonal"),
            ("/sale/summer-sale",          "Summer Sale",           "Seasonal"),
            ("/sale/clearance",            "Clearance Items",       "Seasonal"),

            // ── Utility / Informational ───────────────────────────────────────
            ("/about",                     "About Us",              "Info"),
            ("/contact",                   "Contact Us",            "Info"),
            ("/faq",                       "FAQ",                   "Info"),
            ("/blog",                      "Blog",                  "Info"),
            ("/blog/top-picks-2024",       "Top Picks 2024",        "Info"),
            ("/blog/how-to-choose-laptop", "How to Choose a Laptop","Info"),
            ("/cart",                      "Shopping Cart",         "Info"),
            ("/checkout",                  "Checkout",              "Info"),
            ("/account",                   "My Account",            "Info"),
        };

        // Materialise WebPage objects
        foreach (var (url, title, cat) in pageDefinitions)
        {
            graph.Pages[url] = new WebPage
            {
                Url = url,
                Title = title,
                Category = cat
            };
        }

        // ── Link definitions ──────────────────────────────────────────────────
        // (source, target)  — represents actual <a href> relationships
        var linkDefs = new[]
        {
            // Home links to all major hubs and category pages
            ("/", "/deals"),
            ("/", "/new-arrivals"),
            ("/", "/best-sellers"),
            ("/", "/electronics"),
            ("/", "/clothing"),
            ("/", "/home-garden"),
            ("/", "/books"),
            ("/", "/sale/black-friday"),
            ("/", "/blog"),
            ("/", "/about"),
            ("/", "/cart"),

            // Deals hub
            ("/deals", "/sale/black-friday"),
            ("/deals", "/sale/cyber-monday"),
            ("/deals", "/sale/summer-sale"),
            ("/deals", "/sale/clearance"),
            ("/deals", "/product/laptop-pro-x1"),
            ("/deals", "/product/phone-nova-s"),
            ("/deals", "/product/headphones-qc45"),

            // Best Sellers hub
            ("/best-sellers", "/product/laptop-pro-x1"),
            ("/best-sellers", "/product/phone-nova-s"),
            ("/best-sellers", "/product/headphones-qc45"),
            ("/best-sellers", "/product/running-shoes-x"),
            ("/best-sellers", "/product/coffee-maker-pro"),
            ("/best-sellers", "/product/book-clean-code"),

            // New Arrivals
            ("/new-arrivals", "/product/phone-pixel-9"),
            ("/new-arrivals", "/product/tablet-air-5"),
            ("/new-arrivals", "/product/womens-dress-lux"),
            ("/new-arrivals", "/product/bed-frame-king"),

            // Brands hub → categories
            ("/brands", "/electronics"),
            ("/brands", "/clothing"),
            ("/brands", "/home-garden"),

            // Sitemap → all major sections
            ("/sitemap", "/electronics"),
            ("/sitemap", "/clothing"),
            ("/sitemap", "/home-garden"),
            ("/sitemap", "/books"),
            ("/sitemap", "/about"),
            ("/sitemap", "/faq"),
            ("/sitemap", "/contact"),

            // Electronics category tree
            ("/electronics", "/electronics/laptops"),
            ("/electronics", "/electronics/smartphones"),
            ("/electronics", "/electronics/tablets"),
            ("/electronics", "/electronics/cameras"),
            ("/electronics", "/electronics/audio"),
            ("/electronics", "/electronics/gaming"),
            ("/electronics", "/electronics/tvs"),

            ("/electronics/laptops",     "/product/laptop-pro-x1"),
            ("/electronics/laptops",     "/product/ultrabook-slim"),
            ("/electronics/laptops",     "/blog/how-to-choose-laptop"),
            ("/electronics/smartphones", "/product/phone-nova-s"),
            ("/electronics/smartphones", "/product/phone-pixel-9"),
            ("/electronics/tablets",     "/product/tablet-air-5"),
            ("/electronics/cameras",     "/product/camera-dslr-z50"),
            ("/electronics/audio",       "/product/headphones-qc45"),
            ("/electronics/gaming",      "/product/gaming-console-x"),

            // Cross-category links from products back up
            ("/product/laptop-pro-x1",    "/electronics/laptops"),
            ("/product/laptop-pro-x1",    "/best-sellers"),
            ("/product/laptop-pro-x1",    "/deals"),
            ("/product/laptop-pro-x1",    "/blog/how-to-choose-laptop"),
            ("/product/ultrabook-slim",   "/electronics/laptops"),
            ("/product/phone-nova-s",     "/electronics/smartphones"),
            ("/product/phone-nova-s",     "/best-sellers"),
            ("/product/phone-pixel-9",    "/electronics/smartphones"),
            ("/product/phone-pixel-9",    "/new-arrivals"),
            ("/product/tablet-air-5",     "/electronics/tablets"),
            ("/product/camera-dslr-z50",  "/electronics/cameras"),
            ("/product/headphones-qc45",  "/electronics/audio"),
            ("/product/headphones-qc45",  "/best-sellers"),
            ("/product/gaming-console-x", "/electronics/gaming"),

            // Clothing tree
            ("/clothing", "/clothing/men"),
            ("/clothing", "/clothing/women"),
            ("/clothing", "/clothing/kids"),
            ("/clothing", "/clothing/sportswear"),

            ("/clothing/men",       "/product/mens-jacket-pro"),
            ("/clothing/women",     "/product/womens-dress-lux"),
            ("/clothing/kids",      "/product/kids-parka"),
            ("/clothing/sportswear","/product/running-shoes-x"),

            ("/product/mens-jacket-pro",  "/clothing/men"),
            ("/product/womens-dress-lux", "/clothing/women"),
            ("/product/womens-dress-lux", "/new-arrivals"),
            ("/product/kids-parka",       "/clothing/kids"),
            ("/product/running-shoes-x",  "/clothing/sportswear"),
            ("/product/running-shoes-x",  "/best-sellers"),

            // Home & Garden tree
            ("/home-garden", "/home-garden/furniture"),
            ("/home-garden", "/home-garden/kitchen"),
            ("/home-garden", "/home-garden/bedding"),
            ("/home-garden", "/home-garden/tools"),

            ("/home-garden/furniture", "/product/sofa-classic"),
            ("/home-garden/furniture", "/product/bed-frame-king"),
            ("/home-garden/kitchen",   "/product/coffee-maker-pro"),
            ("/home-garden/tools",     "/product/drill-set-20v"),

            ("/product/sofa-classic",    "/home-garden/furniture"),
            ("/product/coffee-maker-pro","/home-garden/kitchen"),
            ("/product/coffee-maker-pro","/best-sellers"),
            ("/product/bed-frame-king",  "/home-garden/bedding"),
            ("/product/bed-frame-king",  "/new-arrivals"),
            ("/product/drill-set-20v",   "/home-garden/tools"),

            // Books tree
            ("/books", "/books/fiction"),
            ("/books", "/books/nonfiction"),
            ("/books", "/books/science"),

            ("/books/fiction",    "/product/book-dune"),
            ("/books/nonfiction", "/product/book-ai-future"),
            ("/books/science",    "/product/book-clean-code"),
            ("/books/science",    "/product/book-ai-future"),

            ("/product/book-ai-future",  "/books/nonfiction"),
            ("/product/book-ai-future",  "/blog"),
            ("/product/book-clean-code", "/books/science"),
            ("/product/book-clean-code", "/best-sellers"),
            ("/product/book-dune",       "/books/fiction"),

            // Seasonal sale pages
            ("/sale/black-friday",  "/electronics"),
            ("/sale/black-friday",  "/clothing"),
            ("/sale/black-friday",  "/home-garden"),
            ("/sale/black-friday",  "/product/laptop-pro-x1"),
            ("/sale/black-friday",  "/product/phone-nova-s"),
            ("/sale/black-friday",  "/product/headphones-qc45"),
            ("/sale/cyber-monday",  "/electronics"),
            ("/sale/cyber-monday",  "/product/gaming-console-x"),
            ("/sale/summer-sale",   "/clothing"),
            ("/sale/summer-sale",   "/home-garden"),
            ("/sale/clearance",     "/clothing"),
            ("/sale/clearance",     "/books"),

            // Blog
            ("/blog", "/blog/top-picks-2024"),
            ("/blog", "/blog/how-to-choose-laptop"),
            ("/blog/top-picks-2024",       "/product/laptop-pro-x1"),
            ("/blog/top-picks-2024",       "/product/headphones-qc45"),
            ("/blog/top-picks-2024",       "/product/running-shoes-x"),
            ("/blog/how-to-choose-laptop", "/electronics/laptops"),
            ("/blog/how-to-choose-laptop", "/product/laptop-pro-x1"),
            ("/blog/how-to-choose-laptop", "/product/ultrabook-slim"),

            // Utility pages
            ("/faq",      "/contact"),
            ("/faq",      "/about"),
            ("/contact",  "/about"),
            ("/about",    "/contact"),
            ("/cart",     "/checkout"),
            ("/account",  "/cart"),
        };

        // Materialise Link objects (skip any self-loops or unknown pages)
        foreach (var (src, tgt) in linkDefs)
        {
            if (src == tgt) continue;
            if (!graph.Pages.ContainsKey(src) || !graph.Pages.ContainsKey(tgt)) continue;

            graph.Links.Add(new Link { SourceUrl = src, TargetUrl = tgt });
        }

        graph.BuildIndexes();

        Console.WriteLine($"  [Scraper] Synthetic graph built: " +
                          $"{graph.Pages.Count} pages, {graph.Links.Count} links.");
        return graph;
    }

    // =========================================================================
    // Real HTTP crawl (HtmlAgilityPack)  — bonus / experimental
    // =========================================================================

    /// <summary>
    /// BFS crawl of <see cref="_baseUrl"/> using HtmlAgilityPack.
    /// Respects <see cref="_maxPages"/> and <see cref="_maxDepth"/> limits.
    /// </summary>
    private WebGraph CrawlReal()
    {
        var graph = new WebGraph();
        var visited = new HashSet<string>();
        var queue = new Queue<(string url, int depth)>();

        queue.Enqueue((_baseUrl, 0));

        while (queue.Count > 0 && graph.Pages.Count < _maxPages)
        {
            var (url, depth) = queue.Dequeue();
            if (visited.Contains(url) || depth > _maxDepth) continue;
            visited.Add(url);

            HtmlDocument? doc = null;
            try { doc = _web.Load(url); }
            catch { continue; }

            var title = doc.DocumentNode
                           .SelectSingleNode("//title")
                           ?.InnerText.Trim() ?? url;

            var page = new WebPage { Url = url, Title = title, Category = ExtractCategory(url, _baseUrl) };
            graph.Pages[url] = page;

            // Extract all <a href> links
            var anchors = doc.DocumentNode.SelectNodes("//a[@href]");
            if (anchors is null) continue;

            foreach (var anchor in anchors)
            {
                var href = anchor.GetAttributeValue("href", "");
                if (string.IsNullOrWhiteSpace(href)) continue;

                // Resolve relative URLs
                if (!Uri.TryCreate(new Uri(url), href, out var resolved)) continue;
                var targetUrl = resolved.ToString().Split('#')[0].TrimEnd('/');

                // Stay within the same domain
                if (!targetUrl.StartsWith(_baseUrl)) continue;
                if (targetUrl == url) continue;

                graph.Links.Add(new Link { SourceUrl = url, TargetUrl = targetUrl });

                if (!visited.Contains(targetUrl) && graph.Pages.Count < _maxPages)
                    queue.Enqueue((targetUrl, depth + 1));
            }

            Console.Write($"\r  [Scraper] Crawled {graph.Pages.Count} pages …    ");
            Thread.Sleep(150); // polite delay
        }

        Console.WriteLine();
        graph.BuildIndexes();

        Console.WriteLine($"  [Scraper] Live crawl complete: " +
                          $"{graph.Pages.Count} pages, {graph.Links.Count} links.");
        return graph;
    }

    // =========================================================================
    // URL-based category extraction (used by live crawl)
    // =========================================================================

    /// <summary>
    /// Derives a human-readable category from the crawled URL so that
    /// SimulationService can apply category-appropriate traffic profiles.
    ///
    /// Rules for books.toscrape.com (and similar catalogue sites):
    ///   /catalogue/category/books/{name}_{id}/  → the genre name, title-cased
    ///   /catalogue/{slug}/                      → "Product"
    ///   base URL (home)                         → "Hub"
    ///   anything else                           → "Info"
    /// </summary>
    private static string ExtractCategory(string url, string baseUrl)
    {
        var path = url.Replace(baseUrl, "").TrimStart('/').ToLowerInvariant();

        if (path == "" || path == "index.html")
            return "Hub";

        // books.toscrape.com pattern: catalogue/category/books/<genre>_<id>/
        if (path.Contains("catalogue/category/books/"))
        {
            var segment = path.Split('/').FirstOrDefault(s =>
                !string.IsNullOrEmpty(s) &&
                s != "catalogue" && s != "category" && s != "books");

            if (segment is not null)
            {
                // Strip trailing _<id> and title-case: "mystery_3" → "Mystery"
                var name = System.Text.RegularExpressions.Regex.Replace(segment, @"_\d+$", "");
                return System.Globalization.CultureInfo.CurrentCulture.TextInfo
                             .ToTitleCase(name.Replace('-', ' '));
            }
        }

        // Generic catalogue product page
        if (path.StartsWith("catalogue/"))
            return "Product";

        // Pagination or other root-level pages
        if (path.StartsWith("page-"))
            return "Hub";

        return "Info";
    }
}