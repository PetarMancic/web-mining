// =============================================================================
// PageRankEngine.cs
// Core mathematical engine implementing three variants of PageRank:
//
//   1. Standard PageRank (Brin & Page, 1998)
//        PR(i) = (1−d)/N  +  d · Σ_{j→i} PR(j) / OutDeg(j)
//
//   2. Static Weighted PageRank (Xing & Ghorbani, 2004)
//        WPR(i) = (1−d)/N  +  d · Σ_{j→i} WPR(j) · w(i,j)
//        where  w(i,j) = W_in(i,j) · W_out(i,j)
//
//        W_in(i,j)  = In(i)  / Σ_{k: j→k} In(k)
//        W_out(i,j) = Out(i) / Σ_{k: j→k} Out(k)
//
//   3. Dynamic Weighted PageRank
//        DWPR(i) = WPR(i) · DynamicScore(i)
//        followed by global re-normalisation so scores sum to 1.
//
//   All three use the same iterative power-method with convergence
//   detection (L1-norm of successive rank vectors < epsilon).
// =============================================================================

using WeightedPageRank.Models;

namespace WeightedPageRank.Engine;

/// <summary>
/// Iterative Weighted PageRank engine.
/// </summary>
public class PageRankEngine
{
    // ── Hyper-parameters ──────────────────────────────────────────────────────
    /// <summary>Damping factor d (probability that a random surfer follows a link).</summary>
    public double DampingFactor { get; init; } = 0.85;

    /// <summary>Maximum number of power-method iterations.</summary>
    public int MaxIterations { get; init; } = 200;

    /// <summary>Convergence threshold (L1 norm of rank delta).</summary>
    public double Epsilon { get; init; } = 1e-8;

    // =========================================================================
    // Public API
    // =========================================================================

    /// <summary>
    /// Runs all three PageRank variants and writes results back onto
    /// each <see cref="WebPage"/> in the graph.
    /// </summary>
    /// <param name="graph">A fully-indexed <see cref="WebGraph"/>.</param>
    public void ComputeAll(WebGraph graph)
    {
        Console.WriteLine("  [Engine] Computing Standard PageRank …");
        ComputeStandard(graph);

        Console.WriteLine("  [Engine] Computing Static Weighted PageRank …");
        ComputeStaticWeighted(graph);

        Console.WriteLine("  [Engine] Computing Dynamic Weighted PageRank …");
        ComputeDynamic(graph);
    }

    // =========================================================================
    // 1. Standardni PageRank
    // =========================================================================

    /// <summary>
    /// Klasični iterativni PageRank algoritam.
    /// Rezultati se upisuju u <see cref="WebPage.StandardPageRank"/>.
    /// </summary>
    public void ComputeStandard(WebGraph graph)
    {
        var pages = graph.Pages;
        int N = pages.Count;
        if (N == 0) return;

        var urls = pages.Keys.ToList();

        // Inicijalizujemo rang uniformno — svaka stranica počinje sa istom vrednošću
        var rank = urls.ToDictionary(u => u, _ => 1.0 / N);
        var newRank = new Dictionary<string, double>(N);

        for (int iter = 0; iter < MaxIterations; iter++)
        {
            // Prikupljamo rang od "visećih" čvorova (stranice bez odlaznih linkova).
            // Koristimo TryGetValue za bezbedan pristup — stranice koje nisu
            // dostignute tokom pretraživanja tretiramo kao viseće čvorove.
            double danglingSum = urls
                .Where(u => !graph.OutboundLinks.TryGetValue(u, out var ob) || ob.Count == 0)
                .Sum(u => rank[u]);

            double delta = 0;

            foreach (var u in urls)
            {
                // Teleportacioni član + redistribucija ranga visećih čvorova
                double pr = (1.0 - DampingFactor) / N
                          + DampingFactor * (danglingSum / N);

                // Sabiramo doprinose svih prethodnika j → u
                if (!graph.InboundLinks.TryGetValue(u, out var inbound)) continue; // izvlačimo sve linkove koji pokazuju na trenutnu stranicu u ( url je u) 


                foreach (var link in inbound) // za svaki od tih linkova
                {
                    if (!graph.OutboundLinks.TryGetValue(link.SourceUrl, out var srcOut)) continue; // izvlačimo broj odlaznih linkova iz prethodne stranice
                    int outDeg = srcOut.Count;
                    if (outDeg > 0)
                        pr += DampingFactor * rank[link.SourceUrl] / outDeg;
                }

                newRank[u] = pr;
                delta += Math.Abs(pr - rank[u]); // pratimo ukupnu promenu ranga
            }

            // Zamenjujemo stare vrednosti novima
            foreach (var u in urls) rank[u] = newRank[u];

            if (delta < Epsilon)
            {
                Console.WriteLine($"    Konvergirao nakon {iter + 1} iteracija.");
                break;
            }
        }

        // Upisujemo finalne vrednosti u svaku stranicu
        foreach (var u in urls)
            pages[u].StandardPageRank = rank[u];
    }

    // =========================================================================
    // 2. Statički težinski PageRank  (Xing & Ghorbani, 2004)
    // =========================================================================

    /// <summary>
    /// Računa težine linkova w(i,j) = W_in(i,j) · W_out(i,j) i pokreće
    /// iteraciju težinske stepenaste metode.
    /// Rezultati se upisuju u <see cref="WebPage.StaticWPR"/>.
    /// </summary>
    public void ComputeStaticWeighted(WebGraph graph)
    {
        var pages = graph.Pages;
        int N = pages.Count;
        if (N == 0) return;

        // ── Korak 1: računamo težine linkova ─────────────────────────────────
        AssignLinkWeights(graph);

        var urls = pages.Keys.ToList();

        // Inicijalizujemo rang uniformno
        var wpr = urls.ToDictionary(u => u, _ => 1.0 / N);
        var newWpr = new Dictionary<string, double>(N);

        for (int iter = 0; iter < MaxIterations; iter++)
        {
            // Prikupljamo rang visećih čvorova (stranice bez odlaznih linkova)
            double danglingSum = urls
                .Where(u => !graph.OutboundLinks.TryGetValue(u, out var ob) || ob.Count == 0)
                .Sum(u => wpr[u]);

            double delta = 0;

            foreach (var targetUrl in urls) // ako je P1-> P3,  targetUrl ce bude P3 i sad za nju hocemo da izracunamo koliko joj je page rank
            {
                // Teleportacioni član + redistribucija ranga visećih čvorova
                double pr = (1.0 - DampingFactor) / N
                          + DampingFactor * (danglingSum / N);

                // Σ_{j→i} WPR(j) · w(i,j) — težinski doprinos svih prethodnika
                if (graph.InboundLinks.TryGetValue(targetUrl, out var inboundLinks)) //izvlacimo sve linkove koji pokazuju na stranicu target (P3) i za svaki od tih linkova izvlačimo težinu i rang prethodne stranice (P1 i P2) i množimo ih, pa sabiramo sve te doprinose
                {
                    foreach (var link in inboundLinks)
                        pr += DampingFactor * wpr[link.SourceUrl] * link.Weight; // množimo rang sa težinom linka
                }

                newWpr[targetUrl] = pr;
                delta += Math.Abs(pr - wpr[targetUrl]); // pratimo ukupnu promenu
            }

            // Zamenjujemo stare vrednosti novima
            foreach (var u in urls) wpr[u] = newWpr[u];

            if (delta < Epsilon)
            {
                Console.WriteLine($"    Konvergirao nakon {iter + 1} iteracija.");
                break;
            }
        }

        // Upisujemo finalne vrednosti u svaku stranicu
        foreach (var u in urls)
            pages[u].StaticWPR = wpr[u];
    }

    // =========================================================================
    // 3. Dinamički težinski PageRank
    // =========================================================================
    /// <summary>
    /// Skalira Statički WPR pomoću <see cref="WebPage.DynamicScore"/> svake stranice
    /// i normalizuje rezultat tako da finalna raspodela suma na 1.
    /// Rezultati se upisuju u <see cref="WebPage.DynamicWPR"/>.
    /// </summary>
    public void ComputeDynamic(WebGraph graph)
    {
        var pages = graph.Pages.Values.ToList();

        // Računamo nenormalizovane dinamičke skorove — množimo statički rang sa dinamičkim skorom
        var raw = pages.ToDictionary(
            p => p.Url,
            p => p.StaticWPR * p.DynamicScore);

        // Normalizujemo tako da zbir svih vrednosti bude 1 (čuvamo semantiku verovatnoće)
        double total = raw.Values.Sum();
        if (total <= 0) total = 1; // zaštita od deljenja nulom

        foreach (var page in pages)
            page.DynamicWPR = raw[page.Url] / total;
    }

    // =========================================================================
    // Računanje težina linkova
    // =========================================================================
    /// <summary>
    /// Računa i dodeljuje težinu w(i,j) svakom <see cref="Link"/>-u u grafu.
    ///
    /// Za link j → i:
    ///   W_in(i,j)  = In(i)  / Σ_{k: j→k} In(k)
    ///   W_out(i,j) = Out(i) / Σ_{k: j→k} Out(k)
    ///   w(i,j)     = W_in(i,j) · W_out(i,j)
    ///
    /// Težine se zatim normalizuju po redu (po izvornoj stranici) tako da
    /// Σ_{k: j→k} w(k,j) = 1, čime se čuvaju stohastička svojstva.
    /// </summary>
    private void AssignLinkWeights(WebGraph graph)
    {
        // Za svaku izvornu stranicu j, računamo zbir imenilaca
        foreach (var (sourceUrl, outLinks) in graph.OutboundLinks)
        {
            if (outLinks.Count == 0) continue;

            // Prolazi kroz sve odlazne linkove stranice j, i sabira koliko DOLAZNIH linkova ima svaka od tih stranica na koju pokazuje j 
            double totalIn = outLinks
                .Where(l => graph.Pages.ContainsKey(l.TargetUrl))
                .Sum(l => graph.Pages[l.TargetUrl].IncomingLinkCount);

            // Prolazi kroz sve odlazne linkove stranice j, i sabira koliko ODLAZNIH linkova ima svaka od tih stranica na koju pokazuje j 
            double totalOut = outLinks
                .Where(l => graph.Pages.ContainsKey(l.TargetUrl))
                .Sum(l => graph.Pages[l.TargetUrl].OutgoingLinkCount);

            // Zaštita od deljenja nulom (izolovani čvorovi bez linkova)
            if (totalIn < 1) totalIn = 1;
            if (totalOut < 1) totalOut = 1;

            double weightSum = 0;

            // Prvi prolaz: dodeljujemo sirovu težinu w(i,j) svakom linku
            foreach (var link in outLinks)
            {

                var target = graph.Pages[link.TargetUrl]; //redom uzimamo i1, i2 i3 i za svaku izracunamo udeo

                double wIn = target.IncomingLinkCount / totalIn;   // udeo dolaznih linkova
                double wOut = target.OutgoingLinkCount / totalOut;  // udeo odlaznih linkova

                link.Weight = wIn * wOut;  // konačna težina je proizvod oba faktora
                weightSum += link.Weight;
            }

            // Drugi prolaz: normalizujemo težine tako da zbir svih težina iz j bude 1
            // Ako su sve težine bile 0 (potpuno izolovani čvorovi), dodeljujemo uniformne težine
            if (weightSum < 1e-12)
            {
                double uniform = 1.0 / outLinks.Count;
                foreach (var link in outLinks) link.Weight = uniform;
            }
            else
            {
                foreach (var link in outLinks) link.Weight /= weightSum;
            }
        }
    }
}