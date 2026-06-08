// =============================================================================
// SimulationService.cs
// Simulates realistic user-behaviour signals and injects them into the graph.
//
// Three dynamic factors are modelled:
//
//   1. ClickCount          – total visits / page views (Poisson-distributed
//                            around a category-level mean).
//
//   2. AverageTimeOnPage   – engagement depth in seconds (normally distributed
//                            around a category-level mean with added noise).
//
//   3. SeasonalBoost       – multiplicative event multiplier (e.g. 1.5× on
//                            Black Friday sale pages).
//
// Composite DynamicScore:
//   DynamicScore(i) = α·NormClick(i) + β·NormTime(i) + γ·SeasonalBoost(i)
//
//   where α=0.40, β=0.35, γ=0.25 (weights sum to 1).
//   NormClick and NormTime are min-max normalised to [0.1, 1.0] so that even
//   the least-visited page still carries a small positive weight.
//
// After injection the caller must re-run PageRankEngine.ComputeDynamic()
// to propagate the new DynamicScores into DynamicWPR values.
// =============================================================================

using WeightedPageRank.Models;

namespace WeightedPageRank.Services;

/// <summary>
/// Generates and injects simulated user-behaviour data into a
/// <see cref="WebGraph"/>.
/// </summary>
public class SimulationService
{
    // ── Composite weight hyper-parameters ─────────────────────────────────────
    private const double AlphaClick = 0.40;  // ClickCount contribution
    private const double BetaTime = 0.35;  // AverageTimeOnPage contribution
    private const double GammaBoost = 0.25;  // SeasonalBoost contribution

    // ── Category-level traffic profiles ──────────────────────────────────────
    // (meanClicks, stdClicks, meanTimeSec, stdTimeSec)
    // Covers both the synthetic e-commerce graph categories and real crawl
    // categories extracted from URLs (e.g. books.toscrape.com genres).
    private static readonly Dictionary<string, (int MeanClicks, int StdClicks,
                                                 double MeanTime, double StdTime)>
        CategoryProfiles = new()
        {
            // ── Synthetic e-commerce graph ────────────────────────────────────
            ["Hub"] = (8000, 2000, 45, 10),
            ["Electronics"] = (5000, 1500, 120, 30),
            ["Clothing"] = (4000, 1200, 90, 25),
            ["Home"] = (2500, 800, 75, 20),
            ["Books"] = (1800, 600, 150, 40),
            ["Seasonal"] = (12000, 3000, 60, 15),
            ["Info"] = (1000, 300, 30, 8),
            // ── Live crawl (books.toscrape.com) ──────────────────────────────
            ["Product"] = (3500, 1200, 180, 60),  // individual book pages
            ["Mystery"] = (6200, 1400, 95, 20),
            ["Fiction"] = (5800, 1300, 90, 22),
            ["Romance"] = (5500, 1100, 85, 18),
            ["Fantasy"] = (6500, 1500, 100, 25),
            ["Science Fiction"] = (5900, 1200, 110, 28),
            ["Horror"] = (4800, 1100, 88, 20),
            ["Historical Fiction"] = (3800, 900, 92, 22),
            ["History"] = (3200, 800, 105, 30),
            ["Thriller"] = (5100, 1000, 88, 19),
            ["Poetry"] = (1900, 600, 120, 35),
            ["Business"] = (4200, 900, 130, 35),
            ["Young Adult"] = (5600, 1200, 78, 18),
            ["Childrens"] = (4100, 900, 65, 15),
            ["Biography"] = (2800, 700, 115, 30),
            ["Self Help"] = (4600, 1000, 125, 32),
            ["Health"] = (3300, 800, 110, 28),
            ["Travel"] = (2900, 700, 95, 22),
            ["Sports And Games"] = (3700, 850, 88, 20),
            ["Crime"] = (4900, 1000, 90, 21),
            ["Parenting"] = (3400, 750, 100, 25),
            ["Food And Drink"] = (4000, 900, 82, 20),
            ["New Adult"] = (3600, 800, 85, 19),
            ["Short Stories"] = (2500, 650, 75, 18),
            ["Christian Fiction"] = (2200, 600, 88, 20),
            ["Humor"] = (3800, 850, 70, 16),
            ["Music"] = (2600, 650, 95, 22),
            ["Art"] = (2400, 600, 110, 28),
        };

    // ── Seasonal boost table (synthetic graph) ───────────────────────────────
    private static readonly Dictionary<string, double> SeasonalBoostedUrls = new()
    {
        ["/sale/black-friday"] = 2.5,
        ["/sale/cyber-monday"] = 2.0,
        ["/sale/summer-sale"] = 1.4,
        ["/sale/clearance"] = 1.2,
        ["/deals"] = 1.6,
        ["/best-sellers"] = 1.3,
        ["/product/laptop-pro-x1"] = 1.5,
        ["/product/phone-nova-s"] = 1.4,
        ["/product/headphones-qc45"] = 1.3,
    };

    // ── Seasonal boost patterns for live crawls ───────────────────────────────
    // Applied by substring match on the URL path. Simulates a "Summer Reading"
    // campaign: Fiction/Mystery/Fantasy genres and the homepage get a boost.
    private static readonly List<(string UrlContains, double Boost)> SeasonalPatterns = new()
    {
        ("catalogue/category/books/mystery",        2.0),
        ("catalogue/category/books/fantasy",        1.8),
        ("catalogue/category/books/fiction",        1.7),
        ("catalogue/category/books/science-fiction",1.6),
        ("catalogue/category/books/thriller",       1.5),
        ("catalogue/category/books/romance",        1.4),
        ("catalogue/category/books/young-adult",    1.3),
        ("catalogue/category/books/horror",         1.2),
    };

    private readonly Random _rng;

    public SimulationService(int? seed = 42)
    {
        _rng = seed.HasValue ? new Random(seed.Value) : new Random();
    }

    // =========================================================================
    // Public API
    // =========================================================================

    /// <summary>
    /// Injects simulated ClickCount, AverageTimeOnPage, SeasonalBoost and the
    /// derived DynamicScore into every page in <paramref name="graph"/>.
    /// </summary>
    public void InjectDynamicData(WebGraph graph)
    {
        Console.WriteLine("  [Simulation] Injecting user-behaviour data …");

        var pages = graph.Pages.Values.ToList();

        foreach (var page in pages)
        {
            // ── 1. ClickCount  (Poisson-approximated with Normal + clamp) ────
            var profile = GetProfile(page.Category);

            page.ClickCount = Math.Max(10,
                (int)SampleNormal(profile.MeanClicks, profile.StdClicks));

            // ── 2. AverageTimeOnPage (seconds, Normal + clamp) ────────────────
            page.AverageTimeOnPage = Math.Max(5.0,
                SampleNormal(profile.MeanTime, profile.StdTime));

            // ── 3. SeasonalBoost ──────────────────────────────────────────────
            // First try exact URL match (synthetic graph), then pattern match
            // (live crawl), then default to 1.0.
            if (SeasonalBoostedUrls.TryGetValue(page.Url, out var boost))
            {
                page.SeasonalBoost = boost; //ako je nasao url
            }
            else //nije nasao url- onda se proverava pattern
            {
                var matched = SeasonalPatterns.FirstOrDefault(
                    p => page.Url.Contains(p.UrlContains, StringComparison.OrdinalIgnoreCase));
                page.SeasonalBoost = matched != default ? matched.Boost : 1.0;
            }
        }

        // ── 4. nalazimo max/min broj klikova, i max/min vreme provedeno na stranici, da bismo mogli da normalizujemo
        double minClicks = pages.Min(p => p.ClickCount);
        double maxClicks = pages.Max(p => p.ClickCount);
        double minTime = pages.Min(p => p.AverageTimeOnPage);
        double maxTime = pages.Max(p => p.AverageTimeOnPage);

        //nalazimo maksimalnni boost kako bismo normalizovali vrednosti
        double maxBoost = Math.Max(
            SeasonalBoostedUrls.Values.DefaultIfEmpty(1.0).Max(),
            SeasonalPatterns.Select(p => p.Boost).DefaultIfEmpty(1.0).Max());

        //todo-> zasto se racuna samo maxboots a ne i min, procitaj 
        foreach (var page in pages)
        {
            double normClick = MinMaxScale(page.ClickCount, minClicks, maxClicks);
            double normTime = MinMaxScale(page.AverageTimeOnPage, minTime, maxTime);

           

            double normBoost = page.SeasonalBoost / maxBoost; //normalizacija 

            //samo racunanje i dodeljivanje dinamickog skora
            page.DynamicScore =
                AlphaClick * normClick +
                BetaTime * normTime +
                GammaBoost * normBoost;
        }

        Console.WriteLine($"  [Simulation] Dynamic data injected into {pages.Count} pages.");
        PrintSummaryStats(pages);
    }

    // =========================================================================
    // Helpers
    // =========================================================================

    private static (int MeanClicks, int StdClicks, double MeanTime, double StdTime)
        GetProfile(string category) =>
            CategoryProfiles.TryGetValue(category, out var p)
                ? p
                : (1000, 300, 30, 10);

    /// <summary>Box-Muller transform for Normal(μ, σ) sample.</summary>
    private double SampleNormal(double mu, double sigma)
    {
        double u1 = 1.0 - _rng.NextDouble();
        double u2 = 1.0 - _rng.NextDouble();
        double z = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        return mu + sigma * z;
    }

    /// <summary>Min-max scales a value to [0.1, 1.0].</summary>
    private static double MinMaxScale(double v, double min, double max)
    {
        if (Math.Abs(max - min) < 1e-12) return 0.5;
        double scaled = (v - min) / (max - min);  // [0, 1]
        return 0.1 + scaled * 0.9;                // [0.1, 1.0]
    }

    private static void PrintSummaryStats(List<WebPage> pages)
    {
        Console.WriteLine($"    ClickCount    : " +
            $"min={pages.Min(p => p.ClickCount),6} " +
            $"max={pages.Max(p => p.ClickCount),6} " +
            $"avg={pages.Average(p => p.ClickCount),7:F0}");
        Console.WriteLine($"    TimeOnPage(s) : " +
            $"min={pages.Min(p => p.AverageTimeOnPage),6:F0} " +
            $"max={pages.Max(p => p.AverageTimeOnPage),6:F0} " +
            $"avg={pages.Average(p => p.AverageTimeOnPage),7:F1}");
        Console.WriteLine($"    SeasonalBoost : " +
            $"min={pages.Min(p => p.SeasonalBoost):F2} " +
            $"max={pages.Max(p => p.SeasonalBoost):F2}");
        Console.WriteLine($"    DynamicScore  : " +
            $"min={pages.Min(p => p.DynamicScore):F4} " +
            $"max={pages.Max(p => p.DynamicScore):F4}");
    }
}