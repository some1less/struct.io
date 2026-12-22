using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring;
using Struct.DAL.Models;
using Struct.DAL.Repositories.Interfaces;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

/// <summary>
/// End-to-end characterization tests for the RecommendationEngine against a synthetic catalog
/// (Feedback - Recommendation Engine). Pins the correct behavior (full build, budget never
/// exceeded) and the known bugs (ActualTotalPrice = 0 on partial builds, invalid purpose silently
/// defaulting to Gaming) so Phase-2 fixes are deliberate.
/// </summary>
public class RecommendationEngineTests
{
    private static RecommendationEngine EngineFor(IEnumerable<Component> catalog) => Engines.Recommendation(catalog);

    [Fact]
    public async Task FullCatalog_ProducesComplete8SlotBuild_WithinBudget()
    {
        var engine = EngineFor(CatalogFactory.FullCoherentCatalog());

        var result = await engine.GenerateRecommendationAsync(new RecommendationRequest { Budget = 12000, Purpose = Purpose.Gaming });

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(8, result.Slots.Count);
        Assert.True(result.ActualTotalPrice > 0);
        Assert.True(result.ActualTotalPrice <= result.TotalBudget,
            $"Total {result.ActualTotalPrice} exceeded budget {result.TotalBudget}");
    }

    [Fact]
    public async Task EverySlot_ReportsItsShareOfTheTotalPrice()
    {
        var engine = EngineFor(CatalogFactory.FullCoherentCatalog());

        var result = await engine.GenerateRecommendationAsync(new RecommendationRequest { Budget = 12000 });

        Assert.Equal(Math.Round(2600m / 7250m, 3), result.Slots.Single(s => s.Category == "Gpu").PriceShare);
        Assert.Equal(1m, result.Slots.Sum(s => s.PriceShare), precision: 2);
    }

    [Fact]
    public async Task FreeParts_GiveAZeroShare_InsteadOfDividingByZero()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.ForEach(c => c.Price = 0);

        var result = await EngineFor(catalog).GenerateRecommendationAsync(new RecommendationRequest { Budget = 12000 });

        Assert.Equal(8, result.Slots.Count);
        Assert.All(result.Slots, s => Assert.Equal(0m, s.PriceShare));
    }

    [Fact]
    public async Task BudgetIsNeverExceeded_AcrossRangeOfBudgets()
    {
        var engine = EngineFor(CatalogFactory.FullCoherentCatalog());

        foreach (var budget in new[] { 6000m, 8000m, 12000m, 20000m })
        {
            var result = await engine.GenerateRecommendationAsync(new RecommendationRequest { Budget = budget, Purpose = Purpose.Gaming });
            if (result.IsSuccess)
                Assert.True(result.ActualTotalPrice <= budget, $"Budget {budget}: spent {result.ActualTotalPrice}");
        }
    }

    [Fact]
    public async Task MissingCoolerCategory_FailsBuild_But_ActualTotalReflectsPickedComponents()
    {
        // Phase 2: a partial build must still report the price of the 7 components it did pick,
        // instead of the old silent ActualTotalPrice = 0.
        var catalog = CatalogFactory.WithoutCategory(Category.Cooler);
        var engine = EngineFor(catalog);

        var result = await engine.GenerateRecommendationAsync(new RecommendationRequest { Budget = 12000, Purpose = Purpose.Gaming });

        Assert.False(result.IsSuccess);
        Assert.Equal(7, result.Slots.Count);                 // cooler slot still has no recommendation
        var expectedTotal = result.Slots.Sum(s => s.Recommendations.First().Component.Price);
        Assert.Equal(expectedTotal, result.ActualTotalPrice); // now reflects what was actually picked
        Assert.True(result.ActualTotalPrice > 0);
    }

    [Fact]
    public async Task FailedSlots_CaptureEveryFailedCategory_NotJustTheLast()
    {
        // Phase 2: with two unfillable slots, both must be reported. The old code only kept the
        // last failure in result.Message.
        var catalog = CatalogFactory.FullCoherentCatalog()
            .Where(c => c.Category != Category.Cooler && c.Category != Category.Ssd)
            .ToList();
        var engine = EngineFor(catalog);

        var result = await engine.GenerateRecommendationAsync(new RecommendationRequest { Budget = 12000, Purpose = Purpose.Gaming });

        Assert.False(result.IsSuccess);
        var failedCategories = result.FailedSlots.Select(f => f.Category).ToList();
        Assert.Contains("Cooler", failedCategories);
        Assert.Contains("Ssd", failedCategories);
        Assert.All(result.FailedSlots, f => Assert.False(string.IsNullOrWhiteSpace(f.Reason)));
    }

    [Fact]
    public async Task DisplayedPerformanceScore_NeverExceedsOne()
    {
        // Phase 2: a maxed-out component scores a normalized 1.0; the internal budget-utilization
        // multiplier (up to x1.05) used for ranking must not leak into the displayed score.
        var catalog = CatalogFactory.FullCoherentCatalog()
            .Where(c => c.Category != Category.Ram)
            .Append(ComponentBuilder.New(Category.Ram, "G.Skill Trident Z5 128GB DDR5")
                .Brand("G.Skill").Price(800)
                .Spec("Type", "DDR5").Spec("Capacity", "128").Spec("Speed", "6000").Spec("Modules", "2"))
            .ToList();
        var engine = EngineFor(catalog);

        var result = await engine.GenerateRecommendationAsync(new RecommendationRequest { Budget = 12000, Purpose = Purpose.Gaming });

        Assert.All(result.Slots, slot =>
            Assert.All(slot.Recommendations, r => Assert.True(r.PerformanceScore <= 1.0,
                $"{slot.Category} rank {r.Rank} score {r.PerformanceScore} exceeded 1.0")));
    }

    [Fact]
    public async Task CpuWithoutBenchmarkMatch_IsNeverRecommended()
    {
        var catalog = CatalogFactory.WithoutCategory(Category.Cpu);
        catalog.Add(ComponentBuilder.New(Category.Cpu, "Unmatched CPU").Price(1000)
            .Spec("Socket", "AM5").Spec("MemoryType", "DDR5").Spec("TDP", "65").Spec("BoostClock", "6"));

        var result = await EngineFor(catalog).GenerateRecommendationAsync(new RecommendationRequest { Budget = 12000, Purpose = Purpose.Gaming });

        Assert.Contains(result.FailedSlots, f => f.Category == "Cpu");
    }

    private static Component Cheap(Category c, string name, params (string, string)[] specs)
    {
        var b = ComponentBuilder.New(c, name).Price(1);
        foreach (var (k, v) in specs) b = b.Spec(k, v);
        return b;
    }

    private static async Task<Component> Pick(Category category, Purpose purpose, params Component[] extra)
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.AddRange(extra);
        var result = await EngineFor(catalog).GenerateRecommendationAsync(new RecommendationRequest { Budget = 12000, Purpose = purpose });
        return result.Slots.Single(s => s.Category == category.ToString()).Recommendations[0].Component is var c
            ? catalog.Single(p => p.Name == c.Name) : null!;
    }

    [Fact]
    public async Task Floors_RejectSmallSsd_SingleStick_WeakOrUnratedPsu_ThatWouldOtherwiseWin()
    {
        // Without its floor each part wins: the SSD and the stick on score, the PSUs on price (no PSU has a score).
        var picked = new[]
        {
            await Pick(Category.Ssd, Purpose.Gaming, Cheap(Category.Ssd, "Tiny SSD", ("Capacity", "512"), ("Interface", "PCIe NVMe 5.0 x4"))),
            await Pick(Category.Ram, Purpose.Gaming, Cheap(Category.Ram, "Single 32GB", ("Type", "DDR5"), ("Capacity", "32"), ("Speed", "6400"), ("Modules", "1"))),
            await Pick(Category.Psu, Purpose.Gaming, Cheap(Category.Psu, "No rating PSU", ("Wattage", "750"))),
            await Pick(Category.Psu, Purpose.Gaming, Cheap(Category.Psu, "White PSU", ("Wattage", "750"), ("Efficiency", "80+ White")))
        };
        Assert.DoesNotContain(picked, p => p.Price == 1);
    }

    [Fact]
    public async Task Floors_AllowBronzePsu()
    {
        Assert.Equal("Bronze PSU", (await Pick(Category.Psu, Purpose.Gaming, Cheap(Category.Psu, "Bronze PSU", ("Wattage", "750"), ("Efficiency", "80+ Bronze")))).Name);
    }

    [Theory]
    [InlineData(Purpose.Gaming)]
    [InlineData(Purpose.Work)]
    [InlineData(Purpose.Office)]
    public async Task Floors_NoPurposeGetsLessThan16GbOfRam(Purpose purpose)
    {
        var catalog = CatalogFactory.FullCoherentCatalog().Where(c => c.Category != Category.Ram).ToList();
        catalog.Add(Cheap(Category.Ram, "Kit 8GB", ("Type", "DDR5"), ("Capacity", "8"), ("Modules", "2")));

        var result = await EngineFor(catalog).GenerateRecommendationAsync(new RecommendationRequest { Budget = 12000, Purpose = purpose });

        Assert.Contains(result.FailedSlots, f => f.Category == "Ram");
    }

    [Theory]
    [InlineData(Purpose.Gaming, false)]
    [InlineData(Purpose.Work, true)]
    [InlineData(Purpose.Office, false)]
    public async Task Floors_OnlyWorkAcceptsASingleRamStick(Purpose purpose, bool accepted)
    {
        var catalog = CatalogFactory.WithoutCategory(Category.Ram);
        catalog.Add(Cheap(Category.Ram, "Single 16GB", ("Type", "DDR5"), ("Capacity", "16"), ("Modules", "1")));

        var result = await EngineFor(catalog).GenerateRecommendationAsync(new RecommendationRequest { Budget = 12000, Purpose = purpose });

        Assert.Equal(accepted, result.Slots.Any(s => s.Category == "Ram"));
    }

    [Theory]
    [InlineData(Category.Ssd, "959", false)]
    [InlineData(Category.Ssd, "960", true)]
    [InlineData(Category.Ssd, null, false)]
    [InlineData(Category.Ram, "15", false)]
    [InlineData(Category.Ram, "16", true)]
    [InlineData(Category.Ram, null, false)]
    public void Floors_CapacityBounds_AreTheSameForEveryPurpose(Category category, string? capacity, bool passes)
    {
        var part = ComponentBuilder.New(category, "part").Spec("Modules", "2");
        if (capacity != null) part.Spec("Capacity", capacity);

        Assert.All(TestConfig.Recommendation.Profiles, p => Assert.Equal(passes, PartFloors.Passes(part.Build(), p.Value.Floors)));
    }

    [Fact]
    public async Task UpgradePass_SpendsLeftoverBudget_ToUpgradeTheGpu()
    {
        // At 9000, greedy can't afford the 4090 in the GPU slot and picks the 4060.
        // The upgrade pass should swap up to the 4090 using leftover budget.
        var engine = EngineFor(CatalogFactory.UpgradableCatalog());

        var result = await engine.GenerateRecommendationAsync(new RecommendationRequest { Budget = 9000, Purpose = Purpose.Gaming });

        Assert.True(result.IsSuccess, result.Message);
        var gpuSlot = result.Slots.Single(s => s.Category == "Gpu");
        Assert.Contains("4090", gpuSlot.Recommendations.First().Component.Name);
        Assert.True(result.ActualTotalPrice <= 9000m);
    }

    [Fact]
    public async Task UpgradePass_NeverExceedsBudget_NorBreaksCompatibility()
    {
        // Both extra GPUs outscore the 4060: one is over the budget, the other needs more than the 1000 W PSU.
        var catalog = CatalogFactory.UpgradableCatalog().Where(c => c.Name != "NVIDIA RTX 4090").ToList();
        catalog.AddRange([
            Gpu("GPU over budget", 20000, "24"),
            ComponentBuilder.New(Category.Gpu, "GPU over the PSU").Price(1300).Spec("TDP", "1500").Spec("Length", "240").Spec("VRAM", "24")
        ]);
        var compat = new CompatibilityEngine(TestConfig.Compatibility, TestConfig.Scoring);

        var result = await EngineFor(catalog).GenerateRecommendationAsync(new RecommendationRequest { Budget = 9000, Purpose = Purpose.Gaming });

        Assert.True(result.IsSuccess, result.Message);
        Assert.True(result.ActualTotalPrice <= 9000m);
        var ctx = new BuildContext();
        foreach (var slot in result.Slots)
        {
            var part = catalog.First(c => c.Name == slot.Recommendations.First().Component.Name);
            Assert.True(compat.CheckCompatibility(ctx, part).IsCompatible, $"{slot.Category} incompatible");
            ctx.Assign(part);
        }
    }

    // TestBenchmarks ranks GPUs by VRAM; the catalog's RTX 4070 has 12 GB.
    private static Component Gpu(string name, decimal price, string vram, string length = "240") =>
        ComponentBuilder.New(Category.Gpu, name).Price(price).Spec("TDP", "200").Spec("Length", length).Spec("VRAM", vram);

    private static async Task<RecommendationResult> Recommend(IEnumerable<Component> catalog) =>
        await EngineFor(catalog).GenerateRecommendationAsync(new RecommendationRequest { Budget = 12000, Purpose = Purpose.Gaming });

    [Fact]
    public async Task BetterButUnaffordablePart_IsCountedAboveChosen()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(Gpu("NVIDIA RTX 4090", 20000, "24"));

        var gpu = (await Recommend(catalog)).Slots.Single(s => s.Category == "Gpu");

        Assert.Equal("NVIDIA RTX 4070", gpu.Recommendations[0].Component.Name);
        Assert.Equal(2, gpu.OverallRank);
        Assert.Equal(2, gpu.OverallCount);
    }

    [Fact]
    public async Task CheaperWeakerPart_IsCounted_BelowChosen()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(Gpu("NVIDIA RTX 4060", 1000, "8"));

        var gpu = (await Recommend(catalog)).Slots.Single(s => s.Category == "Gpu");

        Assert.Equal("NVIDIA RTX 4070", gpu.Recommendations[0].Component.Name);
        Assert.Equal(1, gpu.OverallRank);
        Assert.Equal(2, gpu.OverallCount);
    }

    [Fact]
    public async Task IncompatibleBetterPart_IsNotCounted()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(Gpu("NVIDIA RTX 4090", 2700, "24", length: "500"));

        var gpu = (await Recommend(catalog)).Slots.Single(s => s.Category == "Gpu");

        Assert.Equal(1, gpu.OverallRank);
        Assert.Equal(1, gpu.OverallCount);
    }

    [Fact]
    public async Task Power_ReportsPsuAndRequiredWatts()
    {
        var result = await Recommend(CatalogFactory.FullCoherentCatalog());

        Assert.NotNull(result.Power);
        Assert.Equal(750, result.Power!.PsuWatts);
        Assert.Equal(Math.Ceiling((120 + 200 + TestConfig.Compatibility.PsuBaseLoadWatts) * TestConfig.Compatibility.PsuHeadroom),
            result.Power.RequiredWatts);
    }

    [Fact]
    public async Task Power_IsNull_WhenPsuHasNoWattageSpec()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Single(c => c.Category == Category.Psu).TechnicalSpecs.Remove("Wattage");

        var result = await Recommend(catalog);

        Assert.Null(result.Power);
    }

    [Fact]
    public async Task Rank_DoesNotCountAPartPassMarkDoesNotKnow()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(Gpu("NVIDIA RTX 4090 unmatched", 2000, "24"));

        var gpu = (await Recommend(catalog)).Slots.Single(s => s.Category == "Gpu");

        Assert.Equal(ScoreSource.Benchmark, gpu.Recommendations[0].ScoreSource);
        Assert.Equal(1, gpu.OverallRank);
        Assert.Equal(1, gpu.OverallCount);
    }

    [Fact]
    public async Task Rank_CountsAPinnedChosenPartOnce_ByIdNotInstance()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(Gpu("NVIDIA RTX 4060", 1000, "8"));
        var engine = new RecommendationEngine(new CloningRepository(new StubComponentRepository(catalog)),
            new CompatibilityEngine(TestConfig.Compatibility, TestConfig.Scoring), Engines.MultiStart(), new PerformanceScorer(new TestBenchmarks(), TestConfig.Scoring), new TestBenchmarks(), TestConfig.Recommendation);

        var result = await engine.GenerateRecommendationAsync(
            new RecommendationRequest { Budget = 12000, Purpose = Purpose.Gaming, PinnedComponentIds = [2] });

        var gpu = result.Slots.Single(s => s.Category == "Gpu");
        Assert.True(gpu.IsPinned);
        Assert.Equal(1, gpu.OverallRank);
        Assert.Equal(2, gpu.OverallCount);
    }

    private sealed class CloningRepository(StubComponentRepository inner) : IComponentRepository
    {
        public async Task<Component?> GetByIdAsync(int id)
        {
            var c = await inner.GetByIdAsync(id);
            return c == null ? null : new Component
            {
                Id = c.Id, Name = c.Name, Category = c.Category, Brand = c.Brand, Price = c.Price,
                TechnicalSpecs = new Dictionary<string, string>(c.TechnicalSpecs!)
            };
        }

        public Task AddAsync(Component entity) => inner.AddAsync(entity);
        public void Update(Component entity) => inner.Update(entity);
        public void Delete(Component entity) => inner.Delete(entity);
        public Task SaveChangesAsync() => inner.SaveChangesAsync();
        public Task<IEnumerable<Component>> GetPagedAsync(int page, int pageSize) => inner.GetPagedAsync(page, pageSize);
        public Task<IEnumerable<Component>> GetByCategoryAsync(Category category, int page, int pageSize) =>
            inner.GetByCategoryAsync(category, page, pageSize);
    }
}
