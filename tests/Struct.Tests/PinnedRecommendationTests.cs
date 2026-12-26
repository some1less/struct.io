using Microsoft.AspNetCore.Mvc;
using Struct.API.Controllers;
using Struct.BLL.Core;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Games;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Recommendation.Tasks;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class PinnedRecommendationTests
{
    // Ids follow catalog order: Cpu 1, Gpu 2, Motherboard 3, Ram 4, Psu 5, Ssd 6, Case 7, Cooler 8, then the extras.
    private const int Gpu = 2, Motherboard = 3, Ssd = 6;

    private static Task<RecommendationResult> Recommend(List<Component> catalog, decimal budget, params int[] pinned) =>
        Engines.Recommendation(catalog).GenerateRecommendationAsync(
            new RecommendationRequest { Budget = budget, PinnedComponentIds = pinned });

    [Fact]
    public async Task PinnedGpu_IsInTheResult_MarkedPinned_AtItsPrice()
    {
        var result = await Recommend(CatalogFactory.FullCoherentCatalog(), 12000, Gpu);

        Assert.True(result.IsSuccess, result.Message);
        var gpu = result.Slots.Single(s => s.Category == "Gpu");
        Assert.True(gpu.IsPinned);
        Assert.Equal(2600m, gpu.AllocatedBudget);
        Assert.Equal("NVIDIA RTX 4070", gpu.Recommendations.Single().Component.Name);
        Assert.All(result.Slots.Where(s => s.Category != "Gpu"), s => Assert.False(s.IsPinned));
        Assert.Null(result.MinBudget);
    }

    [Fact]
    public async Task DearPin_PartialBuild_CarriesTheBudgetThatCompletesIt()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(ComponentBuilder.New(Category.Gpu, "Dear GPU").Price(9000).Spec("TDP", "200").Spec("Length", "240"));

        var partial = await Recommend(catalog, 9400, 9);

        Assert.False(partial.IsSuccess);
        Assert.Equal(13700m, partial.MinBudget); // 7250 - 2600 + 9000, up to 100 zł
        var complete = await Recommend(catalog, 13700, 9);
        Assert.True(complete.IsSuccess, complete.Message);
        Assert.Null(complete.MinBudget);
        var short100 = await Recommend(catalog, 13600, 9);
        Assert.False(short100.IsSuccess);
        Assert.Equal(13700m, short100.MinBudget);
    }

    [Fact]
    public async Task PinnedHdd_CountsAsTheDrive_InMinBudget()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(ComponentBuilder.New(Category.Hdd, "Dear disk").Price(5000).Spec("Capacity", "2000"));

        var result = await Recommend(catalog, 8000, 9);

        Assert.Equal(11900m, result.MinBudget); // 7250 - 400 + 5000, no SSD next to the disk
    }

    [Fact]
    public async Task PinnedCpuAndPsu_MinBudgetPaysForTheCardThePsuCanFeed()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(ComponentBuilder.New(Category.Psu, "Small PSU").Price(200).Spec("Wattage", "400"));
        catalog.Add(ComponentBuilder.New(Category.Gpu, "Small card").Price(3000).Spec("TDP", "100").Spec("Length", "200"));

        var partial = await Recommend(catalog, 5000, 1, 9);

        Assert.Equal(7400m, partial.MinBudget); // the dearer small card: the 200 W one is too much for 400 W
        var complete = await Recommend(catalog, 7400, 1, 9);
        Assert.True(complete.IsSuccess, complete.Message);
        Assert.Equal("Small card", complete.Slots.Single(s => s.Category == "Gpu").Recommendations[0].Component.Name);
    }

    // The 200 W card and the 400 W PSU fit only with the 35 W CPU; the power check assumes 65 W while there is none.
    [Fact]
    public async Task PinnedGpu_MinBudgetCountsALowPowerCpu_ThatAllowsASmallerPsu()
    {
        var catalog = CatalogFactory.WithoutCategory(Category.Psu);
        catalog.Add(ComponentBuilder.New(Category.Cpu, "35 W CPU").Price(500)
            .Spec("Socket", "AM5").Spec("MemoryType", "DDR5").Spec("TDP", "35"));
        catalog.Add(ComponentBuilder.New(Category.Psu, "Small PSU").Price(200).Spec("Wattage", "400").Spec("Efficiency", "80+ Gold"));

        var partial = await Recommend(catalog, 3000, Gpu);

        Assert.Equal(5700m, partial.MinBudget);
        var complete = await Recommend(catalog, 5700, Gpu);
        Assert.True(complete.IsSuccess, complete.Message);
        Assert.Equal(5700m, (await Recommend(catalog, 3000)).MinBudget); // the same build without a pin
    }

    // 7250 zł rounds up to 7300, above the budget: only completeness keeps the number out.
    [Fact]
    public async Task CompleteBuild_BelowTheNextWholeHundred_HasNoMinBudget()
    {
        var result = await Recommend(CatalogFactory.FullCoherentCatalog(), 7260);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Null(result.MinBudget);
    }

    [Fact]
    public async Task UnknownId_IsRejected()
    {
        var ex = await Assert.ThrowsAsync<InvalidPinnedPartsException>(() =>
            Recommend(CatalogFactory.FullCoherentCatalog(), 12000, 999));

        Assert.Contains("999", ex.Message);
    }

    [Fact]
    public async Task TwoPinsInOneSlot_AreRejected_AndAHddSharesTheSsdSlot()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(ComponentBuilder.New(Category.Hdd, "Seagate Barracuda 2TB").Price(300).Spec("Capacity", "2 TB"));

        var ex = await Assert.ThrowsAsync<InvalidPinnedPartsException>(() => Recommend(catalog, 12000, Ssd, 9));
        Assert.Contains("compete for the Ssd slot", ex.Message);
    }

    [Fact]
    public async Task PinsPricierThanTheBudget_AreRejected()
    {
        var ex = await Assert.ThrowsAsync<InvalidPinnedPartsException>(() =>
            Recommend(CatalogFactory.FullCoherentCatalog(), 3000, Gpu, Motherboard));
        Assert.Matches(@"Pinned parts cost [\d ]+ zł, [\d ]+ zł more than the 3 000 zł budget\.", ex.Message);
        Assert.Equal(7300m, ex.MinBudget); // the whole build is 7250
    }

    [Fact]
    public async Task PinWithNoPrice_IsRejected_NamingThePart()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(ComponentBuilder.New(Category.Gpu, "Free GPU").Price(0));

        var ex = await Assert.ThrowsAsync<InvalidPinnedPartsException>(() => Recommend(catalog, 12000, 9));

        Assert.Contains("Free GPU", ex.Message);
    }

    [Fact]
    public async Task PinnedCpuPassMarkDoesNotKnow_DoesNotPullTheGpuDown()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        var cpu = ComponentBuilder.New(Category.Cpu, "Unmatched CPU").Price(1000)
            .Spec("Socket", "AM5").Spec("MemoryType", "DDR5").Spec("TDP", "65");
        Component Gpu(string name, decimal price, string vram) =>
            ComponentBuilder.New(Category.Gpu, name).Price(price).Spec("VRAM", vram).Spec("TDP", "200").Spec("Length", "240");
        catalog.AddRange([cpu, Gpu("GPU 24GB", 3000, "24"), Gpu("GPU 2GB", 500, "2")]);

        var result = await Engines.Recommendation(catalog).GenerateRecommendationAsync(
            new RecommendationRequest { Budget = 12000, Purpose = Purpose.Gaming, PinnedComponentIds = [9] });

        Assert.Equal("GPU 24GB", result.Slots.Single(s => s.Category == "Gpu").Recommendations[0].Component.Name);
    }

    [Fact]
    public async Task PinnedGpuPassMarkDoesNotKnow_DoesNotPullTheCpuDown()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        var gpu = ComponentBuilder.New(Category.Gpu, "Unmatched GPU").Price(1000).Spec("TDP", "200").Spec("Length", "240");
        var slowCpu = ComponentBuilder.New(Category.Cpu, "Slow CPU").Price(500)
            .Spec("Socket", "AM5").Spec("MemoryType", "DDR5").Spec("TDP", "65").Spec("BoostClock", "1");
        catalog.AddRange([gpu, slowCpu]);

        var result = await Engines.Recommendation(catalog).GenerateRecommendationAsync(
            new RecommendationRequest { Budget = 12000, Purpose = Purpose.Gaming, PinnedComponentIds = [9] });

        Assert.Equal("AMD Ryzen 7 7800X3D", result.Slots.Single(s => s.Category == "Cpu").Recommendations[0].Component.Name);
    }

    [Fact]
    public async Task CandidateWithNaNBenchmark_DoesNotHangTheSearch()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        var gpu = catalog.First(p => p.Category == Category.Gpu);
        var nanGpu = ComponentBuilder.New(Category.Gpu, "NaN GPU").Price(gpu.Price);
        foreach (var (key, value) in gpu.TechnicalSpecs) nanGpu.Spec(key, value);
        catalog.Add(nanGpu.Spec("BenchmarkScore", "NaN"));

        var result = await Task.Run(() => Recommend(catalog, 12000)).WaitAsync(TimeSpan.FromSeconds(20));

        Assert.NotNull(result);
    }

    [Fact]
    public async Task PinsThatDoNotFitEachOther_AreRejected()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(ComponentBuilder.New(Category.Cpu, "Intel Core i5 LGA1700").Price(900)
            .Spec("Socket", "LGA1700").Spec("MemoryType", "DDR5").Spec("TDP", "65"));

        var ex = await Assert.ThrowsAsync<InvalidPinnedPartsException>(() => Recommend(catalog, 12000, 9, Motherboard));

        Assert.Contains("socket", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    // Without the CPU the power check assumes 65 W: GPU + 400 W PSU alone is too much, with the 35 W CPU it fits.
    [Theory]
    [InlineData(400, true)]
    [InlineData(300, false)]
    public async Task PinsAreCheckedAsOneSet_InAnyOrder(int psuWatts, bool fits)
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(ComponentBuilder.New(Category.Cpu, "35 W CPU").Price(500)
            .Spec("Socket", "AM5").Spec("MemoryType", "DDR5").Spec("TDP", "35"));
        catalog.Add(ComponentBuilder.New(Category.Psu, "Small PSU").Price(200).Spec("Wattage", $"{psuWatts}"));
        const int cpu = 9, psu = 10;
        int[][] orders = [[cpu, Gpu, psu], [cpu, psu, Gpu], [Gpu, cpu, psu], [Gpu, psu, cpu], [psu, cpu, Gpu], [psu, Gpu, cpu]];

        foreach (var order in orders)
        {
            if (fits)
                Assert.Equal(3, (await Recommend(catalog, 12000, order)).Slots.Count(s => s.IsPinned));
            else
                Assert.Contains("Insufficient power",
                    (await Assert.ThrowsAsync<InvalidPinnedPartsException>(() => Recommend(catalog, 12000, order))).Message);
        }
    }

    [Fact]
    public async Task PinsThatLeaveTooLittleForTheRest_GiveAPartialBuildWithThePin()
    {
        var result = await Recommend(CatalogFactory.FullCoherentCatalog(), 5000, Gpu);

        Assert.False(result.IsSuccess);
        Assert.NotEmpty(result.FailedSlots);
        Assert.True(result.Slots.Single(s => s.Category == "Gpu").IsPinned);
        Assert.EndsWith("Pinned parts use 2 600 zł of the 5 000 zł budget.", result.Message);
        AssertBlamedOnBudget(result.FailedSlots);
    }

    [Fact]
    public async Task SlotNoPartOfWhichFitsAPin_NamesThatPinOnly()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(ComponentBuilder.New(Category.Cpu, "Lone CPU").Price(900).Spec("Socket", "sTR5"));

        var result = await Recommend(catalog, 12000, Gpu, 9);

        var board = result.FailedSlots.Single(f => f.Category == "Motherboard");
        Assert.Equal("No Motherboard we can recommend fits Lone CPU.", board.Reason);
        Assert.Equal([9], board.BlockedByIds);
        Assert.Null(result.MinBudget);
    }

    [Fact]
    public async Task PinsThatBlockASlotOnlyTogether_AreAllNamed()
    {
        var catalog = CatalogFactory.WithoutCategory(Category.Case);
        catalog.Add(ComponentBuilder.New(Category.Case, "Short case").Price(400).Spec("MaxGpuLength", "200"));
        catalog.Add(ComponentBuilder.New(Category.Case, "Narrow case").Price(400).Spec("MaxCoolerHeight", "100"));

        var result = await Recommend(catalog, 12000, Gpu, 7);

        var failed = Assert.Single(result.FailedSlots);
        Assert.Equal("No Case we can recommend fits NVIDIA RTX 4070 and Thermalright Peerless Assassin.", failed.Reason);
        Assert.Equal([Gpu, 7], failed.BlockedByIds);
    }

    [Fact]
    public async Task SlotWhoseOnlyFittingPartAFloorHides_DoesNotSpeakAboutTheCatalog()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(ComponentBuilder.New(Category.Motherboard, "DDR4 board").Price(500).Spec("Socket", "AM5").Spec("RamType", "DDR4"));
        catalog.Add(ComponentBuilder.New(Category.Ram, "8GB DDR4 kit").Price(200)
            .Spec("Type", "DDR4").Spec("Capacity", "8").Spec("Modules", "2"));

        var result = await Recommend(catalog, 12000, 9);

        var ram = result.FailedSlots.Single(f => f.Category == "Ram");
        Assert.Equal("No Ram we can recommend fits DDR4 board.", ram.Reason);
        Assert.Equal([9], ram.BlockedByIds);
    }

    [Fact]
    public async Task SlotWithNoPartAtAll_IsNotBlamedOnThePins()
    {
        var result = await Recommend(CatalogFactory.WithoutCategory(Category.Cooler), 12000, Gpu);

        AssertBlamedOnBudget(result.FailedSlots);
    }

    private static void AssertBlamedOnBudget(List<FailedSlot> failed)
    {
        Assert.NotEmpty(failed);
        Assert.All(failed, f =>
        {
            Assert.StartsWith($"Could not find a compatible {f.Category} within ", f.Reason);
            Assert.Empty(f.BlockedByIds);
        });
    }
}

public class PinnedRecommendationControllerTests
{
    private static AlgorithmsController Controller() => new(
        Engines.Recommendation(CatalogFactory.FullCoherentCatalog()), null!, null!, TestConfig.Recommendation, new GameBudgets(), new TaskBudgets(), null!);

    [Fact]
    public async Task InvalidPins_Answer400WithTheMessage()
    {
        var response = await Controller().Recommend(new RecommendationRequest { Budget = 12000, PinnedComponentIds = [999] });

        var body = Assert.IsType<BadRequestObjectResult>(response).Value!;
        Assert.Null(body.GetType().GetProperty("MinBudget")!.GetValue(body));
    }

    [Fact]
    public async Task PinsDearerThanTheBudget_Answer400WithMinBudget()
    {
        var response = await Controller().Recommend(new RecommendationRequest { Budget = 3000, PinnedComponentIds = [2, 3] });

        var body = Assert.IsType<BadRequestObjectResult>(response).Value!;
        Assert.Equal(7300m, body.GetType().GetProperty("MinBudget")!.GetValue(body));
        Assert.StartsWith("Pinned parts cost", (string)body.GetType().GetProperty("Message")!.GetValue(body)!);
    }

    [Fact]
    public async Task HugeBudget_Answers400_NotAnOverflow()
    {
        var response = await Controller().Recommend(new RecommendationRequest { Budget = decimal.MaxValue });

        Assert.IsType<BadRequestObjectResult>(response);
    }

    [Fact]
    public async Task ValidPins_Answer200()
    {
        var response = await Controller().Recommend(new RecommendationRequest { Budget = 12000, PinnedComponentIds = [2] });

        Assert.IsType<OkObjectResult>(response);
    }
}
