# Weighted PageRank (WPR) — Web Mining Project
### Master's Level · .NET 8 Console Application

---

## Overview

This project implements the **Weighted PageRank (WPR)** algorithm as proposed by Xing & Ghorbani (2004) and extends it with a **Dynamic Weighted PageRank** layer that incorporates real user-behaviour signals. It demonstrates—concretely and quantitatively—how a page's *importance* shifts when user-engagement data is layered on top of the structural link graph.

---

## Project Structure

```
WeightedPageRank/
├── Models/
│   └── GraphModel.cs          ← WebPage, Link, WebGraph data structures
├── Services/
│   ├── ScraperService.cs      ← Crawl engine (synthetic + live HtmlAgilityPack)
│   ├── SimulationService.cs   ← Dynamic factor injection (clicks, time, seasonal)
│   └── HtmlAgilityPackStub.cs ← Offline stub (replace with NuGet pkg for live crawl)
├── Engine/
│   └── PageRankEngine.cs      ← Standard PR, Static WPR, Dynamic WPR algorithms
├── Program.cs                 ← Entry point & display pipeline
├── WeightedPageRank.csproj
└── README.md
```

---

## How to Build & Run

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8)

### Offline (default — no internet needed)
```bash
cd WeightedPageRank
dotnet build WeightedPageRank.csproj --no-restore
dotnet run --no-build
```

### With Live Crawl (requires NuGet connectivity)
1. Add to `WeightedPageRank.csproj`:
   ```xml
   <ItemGroup>
     <PackageReference Include="HtmlAgilityPack" Version="1.11.61" />
   </ItemGroup>
   ```
2. Delete `Services/HtmlAgilityPackStub.cs`
3. In `Program.cs` change `useRealCrawl: false` → `useRealCrawl: true`
4. `dotnet run`

---

## Algorithm Details

### 1 · Standard PageRank (Brin & Page, 1998)

$$PR(i) = \frac{1-d}{N} + d \sum_{j \to i} \frac{PR(j)}{|Out(j)|}$$

- Uniform link weights (every outgoing link is equal).
- Baseline for comparison.

---

### 2 · Static Weighted PageRank (Xing & Ghorbani, 2004)

$$WPR(i) = \frac{1-d}{N} + d \sum_{j \to i} WPR(j) \cdot w(i,j)$$

Link weight from page **j** to page **i**:

$$w(i,j) = W_{in}(i,j) \cdot W_{out}(i,j)$$

$$W_{in}(i,j) = \frac{In(i)}{\displaystyle\sum_{k:\,j \to k} In(k)}$$

$$W_{out}(i,j) = \frac{Out(i)}{\displaystyle\sum_{k:\,j \to k} Out(k)}$$

| Symbol | Meaning |
|---|---|
| $In(i)$ | In-degree of target page $i$ (how many pages link *to* it) |
| $Out(i)$ | Out-degree of target page $i$ (how many links it contains) |
| $d = 0.85$ | Damping factor |

**Intuition:** A page that is heavily linked-to *and* links out to many others is considered structurally more important, so links pointing to it carry higher weight.

**Row-normalisation:** Weights per source page are normalised so $\sum_{k:\,j\to k} w(k,j) = 1$, preserving the stochastic property of the transition matrix.

---

### 3 · Dynamic Weighted PageRank

$$DWPR(i) = \frac{WPR(i) \cdot DynamicScore(i)}{\displaystyle\sum_k WPR(k) \cdot DynamicScore(k)}$$

#### Dynamic Score

$$DynamicScore(i) = \alpha \cdot \hat{C}(i) + \beta \cdot \hat{T}(i) + \gamma \cdot \hat{S}(i)$$

| Symbol | Factor | Weight |
|---|---|---|
| $\hat{C}(i)$ | Min-max normalised ClickCount | $\alpha = 0.40$ |
| $\hat{T}(i)$ | Min-max normalised AverageTimeOnPage | $\beta = 0.35$ |
| $\hat{S}(i)$ | Normalised SeasonalBoost | $\gamma = 0.25$ |

All values are min-max scaled to **[0.1, 1.0]** so even the least-visited page retains a small positive weight.

#### Why These Weights?

| Factor | Justification |
|---|---|
| **ClickCount (40 %)** | Direct evidence of user demand; most correlated with commercial importance. |
| **AverageTimeOnPage (35 %)** | Engagement depth — a long dwell time signals relevant, high-quality content. |
| **SeasonalBoost (25 %)** | Contextual relevance; a Black Friday page is temporarily critical even with low structural rank. |

---

## Dynamic Factor Catalogue

| Factor | Type | Description | Example Values |
|---|---|---|---|
| `ClickCount` | Integer | Total page visits (Poisson-approx via Normal) | 300 – 14 000 |
| `AverageTimeOnPage` | Float (seconds) | Mean dwell time (Normal + clamp ≥ 5 s) | 26 – 196 s |
| `SeasonalBoost` | Multiplier | Event-driven uplift | 1.0 (none) – 2.5× (Black Friday) |
| `DynamicScore` | Float [0.1, 1.0] | Composite of the three factors above | 0.19 – 0.67 |

---

## How Dynamic Factors Influence the Final Score

The key insight is that **link structure and user behaviour can diverge sharply**:

### Example — "About Us" page
- High structural rank (many pages link to it as a navigation staple).
- Very **low** ClickCount and AverageTimeOnPage (users skip it).
- No seasonal boost.
- Result: drops **21 positions** from Static WPR → Dynamic WPR.

### Example — "Black Friday Deals" page
- Moderate structural rank (linked from Home and Deals hub).
- Very **high** ClickCount (12 000+ during the event).
- SeasonalBoost = **2.5×**.
- Result: surges in Dynamic WPR during the Black Friday simulation window.

### Example — "LaptopPro X1" product page
- Moderate structural rank (multiple in-bound links).
- High ClickCount + above-average time on page + SeasonalBoost 1.5×.
- Result: rises from rank **#7** (Standard PR) → **#2** (Dynamic WPR).

---

## Output Tables

The application prints four console tables:

| Table | Purpose |
|---|---|
| **Three-Way Comparison** | Side-by-side Standard PR / Static WPR / Dynamic WPR for top 15 pages |
| **Rank-Shift Analysis** | Pages with the largest rank movement between Static WPR and Dynamic WPR |
| **Dynamic Factor Breakdown** | Raw ClickCount, TimeOnPage, SeasonalBoost and DynamicScore for top 10 pages |
| **Category Averages** | Mean scores per site category to reveal structural biases |

---

## References

1. Brin, S. & Page, L. (1998). *The anatomy of a large-scale hypertextual web search engine*. Computer Networks, 30(1–7), 107–117.
2. Xing, W. & Ghorbani, A. (2004). *Weighted PageRank algorithm*. Proceedings of the 2nd Annual Conference on Communication Networks and Services Research (CNSR'04).
3. Langville, A. N. & Meyer, C. D. (2006). *Google's PageRank and Beyond: The Science of Search Engine Rankings*. Princeton University Press.
