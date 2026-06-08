// =============================================================================
// Program.cs
// Entry point for the Weighted PageRank demonstration.
//
// Workflow:
//   1. Crawl (synthetic e-commerce graph via ScraperService)
//   2. Compute Standard PageRank            (baseline)
//   3. Compute Static Weighted PageRank     (structural link weights)
//   4. Inject dynamic user-behaviour data   (SimulationService)
//   5. Compute Dynamic Weighted PageRank    (behaviour-adjusted)
//   6. Display comparison tables & rank-shift analysis
// =============================================================================

using WeightedPageRank.Engine;
using WeightedPageRank.Models;
using WeightedPageRank.Services;

Console.OutputEncoding = System.Text.Encoding.UTF8;

PrintBanner();

// =============================================================================
// Step 1 — Crawl / build the web graph
// =============================================================================
PrintSection("STEP 1 · Crawl & Build Web Graph");

var scraper = new ScraperService();
var graph = scraper.BuildGraph(useRealCrawl: true);

// =============================================================================
// Step 2 & 3 — Standard PageRank + Static WPR
// =============================================================================
PrintSection("STEP 2 · Compute Standard & Static Weighted PageRank");

var engine = new PageRankEngine
{
    DampingFactor = 0.85,
    MaxIterations = 200,
    Epsilon = 1e-8
};

engine.ComputeStandard(graph);
engine.ComputeStaticWeighted(graph);

// Temporarily zero out DynamicScore so that the pre-injection DynamicWPR
// equals StaticWPR (score × 1.0 → no change)
foreach (var p in graph.Pages.Values) p.DynamicScore = 1.0;
engine.ComputeDynamic(graph);   // ≡ StaticWPR before injection

// =============================================================================
// Step 4 — Inject dynamic user-behaviour data
// =============================================================================
PrintSection("STEP 3 · Inject Dynamic User-Behaviour Data");

var simulation = new SimulationService(seed: 42);
simulation.InjectDynamicData(graph);

// =============================================================================
// Step 5 — Recompute Dynamic WPR with behaviour data
// =============================================================================
PrintSection("STEP 4 · Recompute Dynamic Weighted PageRank");

engine.ComputeDynamic(graph);

// =============================================================================
// Step 6 — Display results
// =============================================================================
PrintSection("STEP 5 · Results");

var allPages = graph.Pages.Values.OrderByDescending(p => p.DynamicWPR).ToList();

DisplayComparisonTable(allPages, topN: 15);
DisplayRankShiftAnalysis(allPages);
DisplayDynamicFactorsTable(allPages, topN: 10);
DisplayCategoryBreakdown(allPages);

// =============================================================================
// Step 7 — Export to CSV
// =============================================================================
PrintSection("STEP 6 · Export to CSV");

var stdRanksExport = BuildRankMap(allPages, p => p.StandardPageRank);
var wprRanksExport = BuildRankMap(allPages, p => p.StaticWPR);
var dwprRanksExport = BuildRankMap(allPages, p => p.DynamicWPR);

ExportCsv(allPages, stdRanksExport, wprRanksExport, dwprRanksExport);

Console.WriteLine();
Console.WriteLine("  ✓  Done. Press any key to exit …");
if (Environment.UserInteractive) Console.ReadKey(intercept: true);

// =============================================================================
// Output helpers
// =============================================================================

static void PrintBanner()
{
    var line = new string('═', 72);
    Console.WriteLine();
    Console.WriteLine($"  {line}");
    Console.WriteLine($"  ║{"  Weighted PageRank (WPR) -- Web Mining Project  ",-70}║");
    Console.WriteLine($"  ║{"  Masters Level Demo -- .NET 8 + HtmlAgilityPack     ",-70}║");
    Console.WriteLine($"  {line}");
    Console.WriteLine();
}

static void PrintSection(string title)
{
    Console.WriteLine();
    Console.WriteLine($"  ┌─ {title} " + new string('─', Math.Max(0, 65 - title.Length)));
    Console.WriteLine();
}

// ── Clean a title: collapse all whitespace to a single space ──────────────────
static string Clean(string s) =>
    System.Text.RegularExpressions.Regex.Replace(s ?? "", @"\s+", " ").Trim();

// ── Truncate after cleaning ───────────────────────────────────────────────────
static string T(string s, int max)
{
    s = Clean(s);
    return s.Length <= max ? s.PadRight(max) : s[..(max - 1)] + "…";
}

// ─────────────────────────────────────────────────────────────────────────────
// Table 1 — Three-way comparison
// ─────────────────────────────────────────────────────────────────────────────
static void DisplayComparisonTable(List<WebPage> allPages, int topN = 15)
{
    var stdRanks = BuildRankMap(allPages, p => p.StandardPageRank);
    var wprRanks = BuildRankMap(allPages, p => p.StaticWPR);
    var dwprRanks = BuildRankMap(allPages, p => p.DynamicWPR);

    // column widths
    const int W_TITLE = 32;
    const int W_CAT = 16;
    // total line: 2 + 4 + 3 + W_TITLE + 1 + W_CAT + 3 + 8+1+3 + 3 + 9+1+3 + 3 + 9+1+3 = ~110
    const int LINE = 112;

    Console.WriteLine();
    Console.WriteLine("  TOP PAGES — THREE-WAY RANKING COMPARISON");
    Console.WriteLine("  " + new string('─', LINE));
    Console.WriteLine(
        $"  {"#",3}  {"Page Title",-W_TITLE}  {"Category",-W_CAT}" +
        $"  {"Std PR",8} {"Rk",3}" +
        $"  {"StaticWPR",9} {"Rk",3}" +
        $"  {"DynWPR",9} {"Rk",3}");
    Console.WriteLine("  " + new string('─', LINE));

    foreach (var (p, i) in allPages.Take(topN).Select((p, i) => (p, i)))
    {
        Console.WriteLine(
            $"  {i + 1,3}  {T(p.Title, W_TITLE)}  {T(p.Category, W_CAT)}" +
            $"  {p.StandardPageRank,8:F5} {stdRanks[p.Url],3}" +
            $"  {p.StaticWPR,9:F5} {wprRanks[p.Url],3}" +
            $"  {p.DynamicWPR,9:F5} {dwprRanks[p.Url],3}");
    }
    Console.WriteLine("  " + new string('─', LINE));
}

// ─────────────────────────────────────────────────────────────────────────────
// Table 2 — Rank-shift analysis
// ─────────────────────────────────────────────────────────────────────────────
static void DisplayRankShiftAnalysis(List<WebPage> allPages)
{
    const int W_TITLE = 36;
    const int W_CAT = 16;
    const int LINE = 80;

    var wprRank = BuildRankMap(allPages, p => p.StaticWPR);
    var dwprRank = BuildRankMap(allPages, p => p.DynamicWPR);

    var shifts = allPages
        .Select(p => new { Page = p, Shift = wprRank[p.Url] - dwprRank[p.Url] })
        .OrderByDescending(x => Math.Abs(x.Shift))
        .Take(12)
        .ToList();

    Console.WriteLine();
    Console.WriteLine("  RANK-SHIFT ANALYSIS  (Static WPR → Dynamic WPR)");
    Console.WriteLine("  " + new string('─', LINE));
    Console.WriteLine(
        $"  {"Page Title",-W_TITLE}  {"Category",-W_CAT}  {"StatRk",6}  {"DynRk",6}  {"Change",8}");
    Console.WriteLine("  " + new string('─', LINE));

    foreach (var s in shifts)
    {
        string arrow = s.Shift > 0 ? "↑" : s.Shift < 0 ? "↓" : "=";
        string label = s.Shift > 0 ? "gained" : s.Shift < 0 ? "dropped" : "no change";
        Console.WriteLine(
            $"  {T(s.Page.Title, W_TITLE)}  {T(s.Page.Category, W_CAT)}" +
            $"  {wprRank[s.Page.Url],6}  {dwprRank[s.Page.Url],6}" +
            $"  {arrow} {Math.Abs(s.Shift),3} {label}");
    }
    Console.WriteLine("  " + new string('─', LINE));
}

// ─────────────────────────────────────────────────────────────────────────────
// Table 3 — Dynamic factor breakdown
// ─────────────────────────────────────────────────────────────────────────────
static void DisplayDynamicFactorsTable(List<WebPage> allPages, int topN = 10)
{
    const int W_TITLE = 36;
    const int LINE = 96;

    Console.WriteLine();
    Console.WriteLine("  DYNAMIC FACTOR BREAKDOWN — TOP PAGES BY DYNAMIC WPR");
    Console.WriteLine("  " + new string('─', LINE));
    Console.WriteLine(
        $"  {"#",3}  {"Page Title",-W_TITLE}  {"Clicks",7}  {"Time(s)",7}  {"Seasonal",8}  {"DynScore",8}  {"DynWPR",9}");
    Console.WriteLine("  " + new string('─', LINE));

    foreach (var (p, i) in allPages.Take(topN).Select((p, i) => (p, i)))
    {
        Console.WriteLine(
            $"  {i + 1,3}  {T(p.Title, W_TITLE)}" +
            $"  {p.ClickCount,7}" +
            $"  {p.AverageTimeOnPage,7:F1}" +
            $"  {p.SeasonalBoost,8:F2}" +
            $"  {p.DynamicScore,8:F4}" +
            $"  {p.DynamicWPR,9:F5}");
    }
    Console.WriteLine("  " + new string('─', LINE));
}

// ─────────────────────────────────────────────────────────────────────────────
// Table 4 — Category averages
// ─────────────────────────────────────────────────────────────────────────────
static void DisplayCategoryBreakdown(List<WebPage> allPages)
{
    const int W_CAT = 20;
    const int LINE = 72;

    Console.WriteLine();
    Console.WriteLine("  AVERAGE SCORES BY CATEGORY");
    Console.WriteLine("  " + new string('─', LINE));
    Console.WriteLine(
        $"  {"Category",-W_CAT}  {"Pages",5}  {"Avg StdPR",10}  {"Avg WPR",10}  {"Avg DynWPR",10}");
    Console.WriteLine("  " + new string('─', LINE));

    var groups = allPages
        .GroupBy(p => Clean(p.Category))
        .OrderByDescending(g => g.Average(p => p.DynamicWPR));

    foreach (var g in groups)
    {
        Console.WriteLine(
            $"  {g.Key,-W_CAT}  {g.Count(),5}" +
            $"  {g.Average(p => p.StandardPageRank),10:F5}" +
            $"  {g.Average(p => p.StaticWPR),10:F5}" +
            $"  {g.Average(p => p.DynamicWPR),10:F5}");
    }
    Console.WriteLine("  " + new string('─', LINE));
}

// ── Utility ───────────────────────────────────────────────────────────────────

static Dictionary<string, int> BuildRankMap(
    List<WebPage> allPages,
    Func<WebPage, double> scoreSelector) =>
    allPages
        .OrderByDescending(scoreSelector)
        .Select((p, i) => (p.Url, Rank: i + 1))
        .ToDictionary(x => x.Url, x => x.Rank);

// =============================================================================
// CSV Export
// =============================================================================

/// <summary>
/// Exports three CSV files to the working directory:
///   1. wpr_all_pages.csv      — full dataset, one row per page, all scores
///   2. wpr_rank_shifts.csv    — rank-shift analysis (Static WPR vs Dynamic WPR)
///   3. wpr_category_avg.csv   — average scores grouped by category
/// </summary>
static void ExportCsv(
    List<WebPage> allPages,
    Dictionary<string, int> stdRanks,
    Dictionary<string, int> wprRanks,
    Dictionary<string, int> dwprRanks)
{
    var outDir = Directory.GetCurrentDirectory();

    // ── 1. Full page dataset ─────────────────────────────────────────────────
    var fullPath = Path.Combine(outDir, "wpr_all_pages.csv");
    using (var w = new StreamWriter(fullPath, append: false, System.Text.Encoding.UTF8))
    {
        w.WriteLine(
            "DynWPR_Rank,Title,URL,Category," +
            "StandardPR,StdPR_Rank," +
            "StaticWPR,StaticWPR_Rank," +
            "DynamicWPR,DynWPR_Rank," +
            "ClickCount,AvgTimeOnPage_s,SeasonalBoost,DynamicScore," +
            "IncomingLinks,OutgoingLinks");

        foreach (var (p, i) in allPages.Select((p, i) => (p, i)))
        {
            w.WriteLine(string.Join(",",
                i + 1,
                CsvQ(Clean(p.Title)),
                CsvQ(p.Url),
                CsvQ(Clean(p.Category)),
                p.StandardPageRank.ToString("F8"),
                stdRanks[p.Url],
                p.StaticWPR.ToString("F8"),
                wprRanks[p.Url],
                p.DynamicWPR.ToString("F8"),
                dwprRanks[p.Url],
                p.ClickCount,
                p.AverageTimeOnPage.ToString("F1"),
                p.SeasonalBoost.ToString("F2"),
                p.DynamicScore.ToString("F6"),
                p.IncomingLinkCount,
                p.OutgoingLinkCount
            ));
        }
    }
    Console.WriteLine($"  [CSV] wpr_all_pages.csv      → {fullPath}");

    // ── 2. Rank-shift analysis ───────────────────────────────────────────────
    var shiftPath = Path.Combine(outDir, "wpr_rank_shifts.csv");
    var wprRankMap = BuildRankMap(allPages, p => p.StaticWPR);
    var dwprRankMap = BuildRankMap(allPages, p => p.DynamicWPR);

    var shifts = allPages
        .Select(p => new
        {
            Page = p,
            StaticRk = wprRankMap[p.Url],
            DynamicRk = dwprRankMap[p.Url],
            Shift = wprRankMap[p.Url] - dwprRankMap[p.Url]
        })
        .OrderByDescending(x => Math.Abs(x.Shift))
        .ToList();

    using (var w = new StreamWriter(shiftPath, append: false, System.Text.Encoding.UTF8))
    {
        w.WriteLine("Title,URL,Category,StaticWPR_Rank,DynamicWPR_Rank,Rank_Change,Direction");
        foreach (var s in shifts)
        {
            string direction = s.Shift > 0 ? "gained" : s.Shift < 0 ? "dropped" : "unchanged";
            w.WriteLine(string.Join(",",
                CsvQ(Clean(s.Page.Title)),
                CsvQ(s.Page.Url),
                CsvQ(Clean(s.Page.Category)),
                s.StaticRk,
                s.DynamicRk,
                s.Shift,
                direction
            ));
        }
    }
    Console.WriteLine($"  [CSV] wpr_rank_shifts.csv    → {shiftPath}");

    // ── 3. Category averages ─────────────────────────────────────────────────
    var catPath = Path.Combine(outDir, "wpr_category_avg.csv");
    var categories = allPages
        .GroupBy(p => Clean(p.Category))
        .OrderByDescending(g => g.Average(p => p.DynamicWPR))
        .ToList();

    using (var w = new StreamWriter(catPath, append: false, System.Text.Encoding.UTF8))
    {
        w.WriteLine("Category,PageCount,Avg_StandardPR,Avg_StaticWPR,Avg_DynamicWPR,Avg_ClickCount,Avg_TimeOnPage_s,Avg_SeasonalBoost");
        foreach (var g in categories)
        {
            w.WriteLine(string.Join(",",
                CsvQ(g.Key),
                g.Count(),
                g.Average(p => p.StandardPageRank).ToString("F8"),
                g.Average(p => p.StaticWPR).ToString("F8"),
                g.Average(p => p.DynamicWPR).ToString("F8"),
                g.Average(p => p.ClickCount).ToString("F0"),
                g.Average(p => p.AverageTimeOnPage).ToString("F1"),
                g.Average(p => p.SeasonalBoost).ToString("F2")
            ));
        }
    }
    Console.WriteLine($"  [CSV] wpr_category_avg.csv   → {catPath}");
}

// ── CSV quote helper: wraps value in quotes and escapes internal quotes ───────
static string CsvQ(string s) => $"\"{s.Replace("\"", "\"\"")}\"";