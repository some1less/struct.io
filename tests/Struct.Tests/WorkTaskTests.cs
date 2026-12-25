using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Struct.API.Controllers;
using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Games;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Recommendation.Tasks;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class WorkTaskTests
{
    private static readonly TestBenchmarks Benchmarks = new();
    private static readonly CompatibilityEngine Compatibility = new(TestConfig.Compatibility, TestConfig.Scoring);
    private static PurposeProfile Work => TestConfig.Recommendation.Profiles[Purpose.Work];

    private static (Purpose Purpose, PurposeProfile Profile) Compose(string[] ids, params Component[] pinned) =>
        TaskProfile.Compose(TestConfig.Recommendation, ids.Select(TestConfig.Tasks.Get).ToList(), pinned);

    private static Component Cpu(string name, decimal price = 1800, double boost = 5) =>
        ComponentBuilder.New(Category.Cpu, name).Price(price).Spec("Socket", "AM5").Spec("MemoryType", "DDR5").Spec("TDP", "65")
            .Spec("Cores", "8").Spec("BoostClock", $"{boost}");

    private static Component Ram16() => ComponentBuilder.New(Category.Ram, "16GB kit")
        .Price(200).Spec("Type", "DDR5").Spec("Capacity", "16").Spec("Speed", "6000").Spec("Modules", "2");

    [Fact]
    public void ACardTask_MovesTheGpuWeight_AndRaisesTheFloors()
    {
        var shared = TestConfig.Recommendation;

        var (purpose, profile) = TaskProfile.Compose(shared, [TestConfig.Tasks.Get("3d")], []);

        Assert.Equal(Purpose.Work, purpose);
        Assert.Equal(Work.Sequence, profile.Sequence);
        Assert.Equal(0.30, profile.Weights[Category.Gpu], 9);
        Assert.Equal(0.20, profile.Weights[Category.Cpu], 9);
        Assert.Equal(1.0, profile.Weights.Values.Sum(), 9);
        Assert.Equal(Work.Floors with { MinCpuCores = 8, MinRamCapacityGb = 32, MinGpuVramGb = 8 }, profile.Floors);
        Assert.Equal(Work.Weights, shared.Profiles[Purpose.Work].Weights);
    }

    [Fact]
    public void NoCardTask_DropsTheGpuSlot_AndTheOtherWeightsKeepTheirProportions()
    {
        var (_, profile) = Compose(["programming"]);

        Assert.DoesNotContain(Category.Gpu, profile.Sequence);
        Assert.Equal(profile.Weights.Keys.Order(), profile.Sequence.Order());
        Assert.Equal(0.40 / 0.90, profile.Weights[Category.Cpu], 9);
        Assert.Equal(Work.Weights[Category.Ram] / 0.90, profile.Weights[Category.Ram], 9);
        Assert.Equal(1.0, profile.Weights.Values.Sum(), 9);
        Assert.True(profile.Floors.RequireCpuGraphics);
    }

    [Fact]
    public void Office_IsScoredAsOffice_AndIgnoredNextToAnotherTask()
    {
        var office = TestConfig.Recommendation.Profiles[Purpose.Office];

        var (purpose, profile) = Compose(["office"]);
        var (mixed, mixedProfile) = Compose(["office", "3d"]);

        Assert.Equal(Purpose.Office, purpose);
        Assert.Equal(office.Sequence.Where(c => c != Category.Gpu), profile.Sequence);
        Assert.Equal(office.Weights[Category.Cpu] / (1 - office.Weights[Category.Gpu]), profile.Weights[Category.Cpu], 9);
        Assert.Equal(Purpose.Work, mixed);
        Assert.Equal(Compose(["3d"]).Profile.Weights, mixedProfile.Weights);
        Assert.Equal(Compose(["3d"]).Profile.Floors, mixedProfile.Floors);
    }

    [Fact]
    public void AnOfficeTaskWithMinimums_GetsThem()
    {
        var office = TestConfig.Tasks.Get("office") with { NeedsGpu = true, MinCpuCores = 12, MinRamGb = 32 };

        var (_, profile) = TaskProfile.Compose(TestConfig.Recommendation, [office], []);

        Assert.Equal((12.0, 32.0), (profile.Floors.MinCpuCores, profile.Floors.MinRamCapacityGb));
        Assert.Contains(Category.Gpu, profile.Sequence);
        Assert.False(profile.Floors.RequireCpuGraphics);
    }

    [Fact]
    public void SeveralTasks_TakeTheMeanWeight_AndTheStrictestMinimums()
    {
        var (_, profile) = Compose(["programming", "3d"]);

        Assert.Equal(0.20, profile.Weights[Category.Gpu], 9);
        Assert.Equal(0.30, profile.Weights[Category.Cpu], 9);
        Assert.Equal((8.0, 32.0, 8.0), (profile.Floors.MinCpuCores, profile.Floors.MinRamCapacityGb, profile.Floors.MinGpuVramGb));
        Assert.False(profile.Floors.RequireCpuGraphics);
    }

    [Fact]
    public void APinnedCard_OrAPinnedCpuWithoutGraphics_KeepsTheSlot()
    {
        Component card = ComponentBuilder.New(Category.Gpu, "card");
        foreach (var pinned in new[] { card, Cpu("AMD Ryzen 5 7500F") })
        {
            var (_, profile) = Compose(["programming"], pinned);

            Assert.Equal(0.10, profile.Weights[Category.Gpu], 9);
            Assert.False(profile.Floors.RequireCpuGraphics);
        }

        Assert.DoesNotContain(Category.Gpu, Compose(["programming"], Cpu("AMD Ryzen 5 7600")).Profile.Sequence);
    }

    // So that the minimum budget of a set of Work tasks is the highest one in it.
    // Office also wants two RAM modules, so it can cost more than Programming.
    [Fact]
    public void ShippedMinimums_Nest()
    {
        var ordered = new[] { "office", "programming", "photo-video", "3d" }.Select(TestConfig.Tasks.Get).ToList();

        Assert.Equal(ordered.Count, TestConfig.Tasks.All.Count);
        foreach (var (lower, higher) in ordered.Zip(ordered.Skip(1)))
            Assert.True(lower.MinCpuCores <= higher.MinCpuCores && lower.MinRamGb <= higher.MinRamGb
                        && lower.MinGpuVramGb <= higher.MinGpuVramGb && (!lower.NeedsGpu || higher.NeedsGpu), higher.Id);
    }

    [Fact]
    public void Settings_AreValidated()
    {
        var shipped = TestConfig.Tasks;
        var task = shipped.Get("3d");
        TaskSettings With(params WorkTask[] tasks) => new() { All = [.. tasks] };

        Assert.Same(shipped, shipped.Validated(TestConfig.Recommendation));
        foreach (var bad in new[]
                 {
                     With(task, task), With(task with { Id = "" }), With(task with { Sources = [] }),
                     With(task with { GpuWeight = 0 }), With(task with { GpuWeight = 0.5 }), With(task with { ScoredAs = Purpose.Gaming })
                 })
            Assert.Throws<InvalidOperationException>(() => bad.Validated(TestConfig.Recommendation));
    }

    private static TaskRecommendationEngine Engine(List<Component> catalog)
    {
        var engine = Engines.Recommendation(catalog);
        return new(engine, engine, new StubComponentRepository(catalog), TestConfig.Recommendation, TestConfig.Tasks);
    }

    private static RecommendationRequest Request(decimal budget, params string[] tasks) =>
        new() { Budget = budget, Purpose = Purpose.Work, Tasks = tasks };

    [Theory]
    [InlineData(Purpose.Gaming)]
    [InlineData(Purpose.Work)]
    public async Task NoTasks_TheWrapperChangesNothing(Purpose purpose)
    {
        var catalog = CatalogFactory.UpgradableCatalog();
        var request = new RecommendationRequest { Budget = 9000, Purpose = purpose };

        var plain = await Engines.Recommendation(catalog).GenerateRecommendationAsync(request);
        var wrapped = await Engine(catalog).GenerateRecommendationAsync(request);

        Assert.Equal(JsonSerializer.Serialize(plain), JsonSerializer.Serialize(wrapped));
    }

    [Fact]
    public async Task AnOfficeBuild_HasNoCard_AndSaysWork()
    {
        var result = await Engine(CatalogFactory.FullCoherentCatalog()).GenerateRecommendationAsync(Request(9000, "office", "office"));

        Assert.True(result.IsSuccess);
        Assert.Equal(Purpose.Work, result.Purpose);
        Assert.Equal(7, result.Slots.Count);
        Assert.DoesNotContain(result.Slots, s => s.Category == "Gpu");
        Assert.Equal(["office"], result.Tasks);
        Assert.Empty(result.UnmetTasks);
    }

    [Fact]
    public async Task WithoutACard_OnlyACpuWithGraphicsIsPicked()
    {
        var catalog = CatalogFactory.WithoutCategory(Category.Cpu);
        catalog.AddRange([Cpu("AMD Ryzen 7 7700", boost: 4), Cpu("AMD Ryzen 7 8700F", boost: 6)]);

        var result = await Engine(catalog).GenerateRecommendationAsync(Request(9000, "programming"));

        Assert.Equal("AMD Ryzen 7 7700", result.Slots.Single(s => s.Category == "Cpu").Recommendations[0].Component.Name);
    }

    [Fact]
    public async Task APinnedWeakPart_MakesOnlyTheTasksItMissesUnmet()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(Ram16());
        var engine = Engine(catalog);
        var request = Request(12000, "programming", "3d");
        request.PinnedComponentIds = [catalog[^1].Id];

        var result = await engine.GenerateRecommendationAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal(["programming", "3d"], result.Tasks);
        Assert.Equal(["3d"], result.UnmetTasks);
    }

    private static async Task<(TaskBudgets Budgets, IReadOnlyList<string> LeftOut)> Budgets(List<Component> catalog)
    {
        var budgets = new TaskBudgets();
        var leftOut = await budgets.ComputeAsync(TestConfig.Tasks, new StubComponentRepository(catalog), Compatibility, Benchmarks,
            TestConfig.Recommendation);
        return (budgets, leftOut);
    }

    [Fact]
    public async Task MinBudget_IsTheCheapestBuildOfTheTask_AndATaskNothingSatisfiesIsLeftOut()
    {
        var catalog = CatalogFactory.WithoutCategory(Category.Ram);
        catalog.Add(Ram16()); // 6950 with the card, 4350 without

        var (budgets, leftOut) = await Budgets(catalog);

        Assert.Equal([("office", 4400m), ("programming", 4400m), ("photo-video", 7000m)],
            budgets.Tasks.Select(t => (t.Id, t.MinBudget)));
        Assert.Equal(["3d"], leftOut);
    }

    [Fact]
    public async Task Budgets_CarryWhatEachTaskAsksFor()
    {
        var (budgets, _) = await Budgets(CatalogFactory.FullCoherentCatalog());

        Assert.Equal(
            TestConfig.Tasks.All.Select(t => (t.Id, t.NeedsGpu, t.MinCpuCores, t.MinRamGb, t.MinGpuVramGb)),
            budgets.Tasks.Select(t => (t.Id, t.NeedsGpu, t.MinCpuCores, t.MinRamGb, t.MinGpuVramGb)));
    }

    [Fact]
    public async Task Config_ListsTheTasks()
    {
        var (budgets, _) = await Budgets(CatalogFactory.FullCoherentCatalog());

        var response = new ConfigController(TestConfig.Recommendation, TestConfig.Objective, new GameBudgets(), budgets).Get();

        var json = JsonSerializer.Serialize(Assert.IsType<OkObjectResult>(response).Value, JsonSerializerOptions.Web);
        Assert.Contains("\"purposes\":[\"Gaming\",\"Work\"]", json);
        Assert.Contains("\"tasks\":[{\"id\":\"office\",\"name\":\"Office\",\"minBudget\":4700,\"needsGpu\":false,", json);
    }

    [Theory]
    [InlineData("office", Purpose.Gaming, 12000, "only for the Work purpose")]
    [InlineData("nope", Purpose.Work, 12000, "Unknown task 'nope'")]
    [InlineData("3d", Purpose.Work, 7000, "3D and rendering needs a budget of at least 7")]
    public async Task Recommend_RejectsTasksItCannotServe(string id, Purpose purpose, int budget, string message)
    {
        var (budgets, _) = await Budgets(CatalogFactory.FullCoherentCatalog());
        var controller = new AlgorithmsController(null!, null!, null!, TestConfig.Recommendation, new GameBudgets(), budgets, null!);

        var response = await controller.Recommend(new RecommendationRequest { Budget = budget, Purpose = purpose, Tasks = [id] });

        var body = Assert.IsType<BadRequestObjectResult>(response).Value!;
        Assert.Contains(message, (string)body.GetType().GetProperty("Message")!.GetValue(body)!);
    }
}
