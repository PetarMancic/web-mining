// =============================================================================
// GraphModel.cs
// Defines the core data structures for the web graph:
//   - WebPage   : represents a crawled page and its attributes
//   - Link      : represents a directed hyperlink between two pages
//   - WebGraph  : the container holding all pages and links
// =============================================================================

namespace WeightedPageRank.Models;

/// <summary>
/// Represents a single crawled web page in the link graph.
/// Holds both structural link-data and dynamic user-behaviour signals.
/// </summary>
public class WebPage
{
    // ── Identity ──────────────────────────────────────────────────────────────
    /// <summary>Unique page identifier (URL or slug).</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>Human-readable page title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Logical section of the site (e.g. "Electronics", "Home").</summary>
    public string Category { get; set; } = string.Empty;

    // ── Link-graph statistics (populated by ScraperService) ───────────────────
    /// <summary>Number of pages that link *to* this page (in-degree).</summary>
    public int IncomingLinkCount { get; set; }

    /// <summary>Number of hyperlinks this page contains (out-degree).</summary>
    public int OutgoingLinkCount { get; set; }

    // ── PageRank scores (populated by PageRankEngine) ─────────────────────────
    /// <summary>Classic PageRank score (baseline).</summary>
    public double StandardPageRank { get; set; }

    /// <summary>
    /// Static Weighted PageRank — uses W_in / W_out link weights
    /// derived from the *structural* in/out-degree counts only.
    /// </summary>
    public double StaticWPR { get; set; }

    /// <summary>
    /// Dynamic Weighted PageRank — StaticWPR further scaled by
    /// the composite DynamicScore that captures real user behaviour.
    /// </summary>
    public double DynamicWPR { get; set; }

    // ── Dynamic user-behaviour signals (injected by SimulationService) ────────
    /// <summary>Total click/visit count recorded for this page.</summary>
    public int ClickCount { get; set; }

    /// <summary>Average time a user spends on this page, in seconds.</summary>
    public double AverageTimeOnPage { get; set; }

    /// <summary>
    /// Multiplicative seasonal boost (e.g. 1.5× during Black Friday,
    /// 1.0× = no boost).
    /// </summary>
    public double SeasonalBoost { get; set; } = 1.0;

    // ── Derived composite score ────────────────────────────────────────────────
    /// <summary>
    /// Normalised composite of ClickCount, AverageTimeOnPage and SeasonalBoost.
    /// Computed once by SimulationService; used as a multiplier in DynamicWPR.
    /// </summary>
    public double DynamicScore { get; set; } = 1.0;

    // ── Display helper ────────────────────────────────────────────────────────
    public override string ToString() =>
        $"[{Category}] {Title} ({Url})";
}

/// <summary>
/// Represents a directed hyperlink from one <see cref="WebPage"/> to another.
/// </summary>
public class Link
{
    /// <summary>URL of the page that *contains* the anchor tag (source).</summary>
    public string SourceUrl { get; set; } = string.Empty;

    /// <summary>URL the anchor tag points to (destination).</summary>
    public string TargetUrl { get; set; } = string.Empty;

    /// <summary>
    /// Combined structural weight  w(i,j) = W_in(i,j) · W_out(i,j).
    /// Populated by <see cref="Engine.PageRankEngine"/>.
    /// </summary>
    public double Weight { get; set; }

    public override string ToString() =>
        $"{SourceUrl}  ──[{Weight:F4}]──►  {TargetUrl}";
}

/// <summary>
/// Container for the entire crawled web graph.
/// Provides fast look-ups used by the PageRank engine.
/// </summary>
public class WebGraph
{
    /// <summary>All crawled pages, keyed by URL.</summary>
    public Dictionary<string, WebPage> Pages { get; } = new();

    /// <summary>All directed links in the graph.</summary>
    public List<Link> Links { get; } = new();

    // ── Adjacency helpers (built once after crawl) ────────────────────────────

    /// <summary>Links grouped by *target* URL  →  used to iterate predecessors.</summary>
    public Dictionary<string, List<Link>> InboundLinks { get; } = new();

    /// <summary>Links grouped by *source* URL  →  used for dangling-node detection.</summary>
    public Dictionary<string, List<Link>> OutboundLinks { get; } = new();

    /// <summary>
    /// Builds the InboundLinks / OutboundLinks indexes and refreshes
    /// IncomingLinkCount / OutgoingLinkCount on every <see cref="WebPage"/>.
    /// Call once after all pages and links have been added.
    /// </summary>
    public void BuildIndexes()
    {
        InboundLinks.Clear();
        OutboundLinks.Clear();

        // Initialise buckets for every known page
        foreach (var url in Pages.Keys)
        {
            InboundLinks[url] = new List<Link>();
            OutboundLinks[url] = new List<Link>();
        }

        // Distribute links into the two indexes.
        // Only include links where BOTH endpoints are known pages — this handles
        // the case where the crawler discovered a target URL but hit the page
        // limit before crawling it, leaving an orphan link in the list.
        foreach (var link in Links)
        {
            if (!Pages.ContainsKey(link.SourceUrl) || !Pages.ContainsKey(link.TargetUrl))
                continue;

            InboundLinks[link.TargetUrl].Add(link);
            OutboundLinks[link.SourceUrl].Add(link);
        }

        // Sync degree counts on each page object
        foreach (var page in Pages.Values)
        {
            page.IncomingLinkCount = InboundLinks.TryGetValue(page.Url, out var inList)
                ? inList.Count : 0;
            page.OutgoingLinkCount = OutboundLinks.TryGetValue(page.Url, out var outList)
                ? outList.Count : 0;
        }
    }
}