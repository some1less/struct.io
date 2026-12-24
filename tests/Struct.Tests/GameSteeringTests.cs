using Mapster;
using Microsoft.AspNetCore.Mvc;
using Struct.API.Controllers;
using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Games;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.DTOs;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class GameSteeringTests
{
    private const string Header = "id,game,gpu_gain,cpu_models,gpu_models,min_threads,min_vram_gb,min_ram_gb,min_storage_gb";
    private static readonly GameSettings Settings = new() { MinGpuWeight = 0.22, MaxGpuWeight = 0.46, SolverTimeLimit = TimeSpan.FromSeconds(3) };
    private static readonly TestBenchmarks Benchmarks = new();
    private static readonly PerformanceScorer Scorer = new(Benchmarks, TestConfig.Scoring);
    private static readonly CompatibilityEngine Compatibility = new(TestConfig.Compatibility, TestConfig.Scoring);

    private static GameCatalog Games(IBenchmarkProvider benchmarks, params string[] rows)
    {
        var path = Path.GetTempFileName();
        File.WriteAllLines(path, rows.Prepend(Header));
        try { return GameCatalog.FromCsv(path, benchmarks); }
        finally { File.Delete(path); }
    }

    private static Game Game(double gain = 1, double threads = 0, double vram = 0, double ram = 0, double ssd = 0, double gpu = 0) =>
        new("g", "G", gain, 0, gpu, threads, vram, ram, ssd);

    private static Component Part(List<Component> catalog, Category category) => catalog.First(c => c.Category == category);

    private static Component Gpu(string name, int vram, decimal price) => ComponentBuilder.New(Category.Gpu, name)
        .Price(price).Spec("VRAM", $"{vram}").Spec("TDP", "200").Spec("Length", "240");

    private static Component Ram(int gb, decimal price) => ComponentBuilder.New(Category.Ram, $"{gb}GB kit")
        .Price(price).Spec("Type", "DDR5").Spec("Capacity", $"{gb}").Spec("Speed", "6000").Spec("Modules", "2");

    private static GameRecommendationEngine Engine(StubComponentRepository repository, GameCatalog games, IRecommendationEngine today) =>
        new(today, repository, Compatibility, Scorer, Benchmarks, Engines.Objective(), Engines.MultiStart(),
            TestConfig.Recommendation, Settings, games);

    private sealed class Fixed(RecommendationResult result) : IRecommendationEngine
    {
        public Task<RecommendationResult> GenerateRecommendationAsync(RecommendationRequest request) => Task.FromResult(result);
    }

    private static RecommendationResult Build(params Component[] parts) => new()
    {
        IsSuccess = true,
        Slots = parts.Select(p => new SlotRecommendation
        {
            Category = p.Category.ToString(),
            Recommendations = [new RankedComponent { Component = p.Adapt<ComponentDto>() }]
        }).ToList()
    };

    private static string Chosen(RecommendationResult result, Category category) =>
        result.Slots.Single(s => s.Category == category.ToString()).Recommendations[0].Component.Name;

    private static RecommendationRequest Request(decimal budget, params string[] games) => new() { Budget = budget, Games = games };

    [Fact]
    public async Task NoGames_TheInnerResultGoesOutUnchanged()
    {
        var today = new RecommendationResult();
        var engine = Engine(new StubComponentRepository([]), Games(Benchmarks), new Fixed(today));

        Assert.Same(today, await engine.GenerateRecommendationAsync(Request(9000)));
        Assert.Empty(today.Games);
        Assert.Empty(today.UnmetGames);
    }

    [Theory]
    [InlineData(new[] { 0.0 }, 0.22)]
    [InlineData(new[] { 1.0 }, 0.46)]
    [InlineData(new[] { -0.5 }, 0.22)]
    [InlineData(new[] { 2.0, 0.0 }, 0.34)]
    public void Steering_MovesWeightBetweenCpuAndGpuOnly(double[] gains, double expectedGpu)
    {
        var profile = TestConfig.Recommendation.Profiles[Purpose.Gaming].Weights;

        var weights = GameSteering.Weights(profile, gains.Select(g => Game(g)).ToList(), Settings);

        Assert.Equal(expectedGpu, weights[Category.Gpu], 9);
        Assert.Equal(profile[Category.Cpu] + profile[Category.Gpu], weights[Category.Cpu] + weights[Category.Gpu], 9);
        Assert.All(weights.Keys.Except([Category.Cpu, Category.Gpu]), c => Assert.Equal(profile[c], weights[c]));
    }

    [Fact]
    public void Minimums_AreCheckedPerField()
    {
        var parts = CatalogFactory.FullCoherentCatalog(); // 16 threads, 12 GB VRAM, 32 GB RAM, 1000 GB SSD
        bool Meets(Category category, Game game) => GameMinimums.Meets(Part(parts, category), game, Benchmarks);

        Assert.True(Meets(Category.Cpu, Game(threads: 16)));
        Assert.False(Meets(Category.Cpu, Game(threads: 17)));
        Assert.True(Meets(Category.Gpu, Game(vram: 12, gpu: 0.5)));
        Assert.False(Meets(Category.Gpu, Game(vram: 16)));
        Assert.False(Meets(Category.Gpu, Game(gpu: 0.6)));
        Assert.False(Meets(Category.Ram, Game(ram: 64)));
        Assert.False(Meets(Category.Ssd, Game(ssd: 2000)));
    }

    [Fact]
    public async Task SeveralGames_TheStrictestMinimumCounts()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(Gpu("16GB card", 16, 3000));
        var repository = new StubComponentRepository(catalog);
        var games = Games(Benchmarks, "low,Low,1,,,,8,,", "high,High,1,,,,16,,");
        var today = Build(catalog.Where(c => c.Name != "16GB card").ToArray());

        var result = await Engine(repository, games, new Fixed(today)).GenerateRecommendationAsync(Request(12000, "low", "high", "low"));

        Assert.Equal("16GB card", Chosen(result, Category.Gpu));
        Assert.Equal(["low", "high"], result.Games);
        Assert.Empty(result.UnmetGames);
    }

    [Fact]
    public async Task RamNeverDropsBelowTodaysBuild()
    {
        var others = CatalogFactory.FullCoherentCatalog().Where(c => c.Category is not (Category.Gpu or Category.Ram)).ToList();
        Component weak = Gpu("weak", 8, 1000), strong = Gpu("strong", 24, 1900), big = Ram(32, 1000), small = Ram(16, 100);
        var repository = new StubComponentRepository([.. others, weak, strong, big, small]);
        var today = Build([.. others, weak, big]);
        // The strong card fits only with the small kit.
        var budget = others.Sum(c => c.Price) + 2000;

        var result = await Engine(repository, Games(Benchmarks, "g,G,1,,,,,,"), new Fixed(today))
            .GenerateRecommendationAsync(Request(budget, "g"));

        Assert.Equal("32GB kit", Chosen(result, Category.Ram));
    }

    [Fact]
    public async Task SteeredBuildNoBetterInCpuOrGpu_TodaysBuildIsShown()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        var repository = new StubComponentRepository(catalog);
        var today = Build(catalog.ToArray());

        var result = await Engine(repository, Games(Benchmarks, "g,G,1,,,,,,"), new Fixed(today))
            .GenerateRecommendationAsync(Request(12000, "g"));

        Assert.Same(today, result);
    }

    [Fact]
    public async Task MinimumsNoBuildCanMeet_AreReportedAsUnmet()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        var repository = new StubComponentRepository(catalog);

        var result = await Engine(repository, Games(Benchmarks, "g,G,1,,,,48,,"), Engines.Recommendation(catalog))
            .GenerateRecommendationAsync(Request(12000, "g"));

        Assert.True(result.IsSuccess);
        Assert.Equal(["g"], result.UnmetGames);
    }

    [Fact]
    public async Task PinnedPartBelowTheMinimums_StaysAndIsReported()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(Gpu("24GB card", 24, 3000));
        var repository = new StubComponentRepository(catalog);
        var today = new RecommendationEngine(repository, Compatibility, Engines.MultiStart(), Scorer, Benchmarks, TestConfig.Recommendation);
        var request = Request(12000, "g");
        request.PinnedComponentIds = [Part(catalog, Category.Gpu).Id];

        var result = await Engine(repository, Games(Benchmarks, "g,G,1,,,,16,,"), today).GenerateRecommendationAsync(request);

        Assert.Equal("NVIDIA RTX 4070", Chosen(result, Category.Gpu));
        Assert.Equal(["g"], result.UnmetGames);
    }

    [Fact]
    public async Task SameGainAndMinimums_GiveTheSameBuild()
    {
        var catalog = CatalogFactory.GreedyTrapCatalog();
        var games = Games(Benchmarks, "a,A,0.4,,,,,,", "b,B,0.4,,,,,,");
        var engine = Engine(new StubComponentRepository(catalog), games, Engines.Recommendation(catalog));

        var a = await engine.GenerateRecommendationAsync(Request(10000, "a"));
        var b = await engine.GenerateRecommendationAsync(Request(10000, "b"));

        Assert.Equal(a.Slots.Select(s => Chosen(a, Enum.Parse<Category>(s.Category))),
            b.Slots.Select(s => Chosen(b, Enum.Parse<Category>(s.Category))));
    }

    private static async Task<(GameBudgets Budgets, IReadOnlyList<string> LeftOut)> Budgets(StubComponentRepository repository, GameCatalog games)
    {
        var budgets = new GameBudgets();
        var leftOut = await budgets.ComputeAsync(games, repository, Compatibility, Benchmarks, TestConfig.Recommendation);
        return (budgets, leftOut);
    }

    [Fact]
    public async Task MinBudget_BuysACompleteBuild_AndNothingBelowDoes()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(Gpu("cheap 8GB card", 8, 900));
        var repository = new StubComponentRepository(catalog);
        var games = Games(Benchmarks, "g,G,1,,,,12,,", "never,Never,1,,,,48,,");

        var (budgets, leftOut) = await Budgets(repository, games);

        var minBudget = Assert.Single(budgets.Games).MinBudget;
        Assert.Equal(["never"], leftOut);
        var engine = new RecommendationEngine(GameMinimums.Only(repository, p => GameMinimums.Meets(p, games.Get("g"), Benchmarks)),
            Compatibility, Engines.Exact(), Scorer, Benchmarks, TestConfig.Recommendation);
        Assert.True((await engine.GenerateRecommendationAsync(Request(minBudget))).IsSuccess);
        Assert.False((await engine.GenerateRecommendationAsync(Request(minBudget - 100))).IsSuccess);
    }

    [Theory]
    [InlineData("g", Purpose.Work, 12000, "Gaming")]
    [InlineData("nope", Purpose.Gaming, 12000, "Unknown game 'nope'")]
    [InlineData("g", Purpose.Gaming, 7000, "G needs a budget of at least 7")]
    public async Task Recommend_RejectsGamesItCannotServe(string id, Purpose purpose, int budget, string message)
    {
        var repository = new StubComponentRepository(CatalogFactory.FullCoherentCatalog());
        var (budgets, _) = await Budgets(repository, Games(Benchmarks, "g,G,1,,,,,,"));
        var controller = new AlgorithmsController(null!, null!, null!, TestConfig.Recommendation, budgets);

        var response = await controller.Recommend(new RecommendationRequest { Budget = budget, Purpose = purpose, Games = [id] });

        var body = Assert.IsType<BadRequestObjectResult>(response).Value!;
        Assert.Contains(message, (string)body.GetType().GetProperty("Message")!.GetValue(body)!);
    }

    [Fact]
    public void Catalog_TakesTheWeakestNamedModel()
    {
        var marks = new BenchmarkScores(new Dictionary<string, double> { ["Fast 9"] = 100, ["Slow 1"] = 25 },
            new Dictionary<string, double>(), new Dictionary<string, double>());

        var game = Games(marks, "g,\"A, B\",0.5,Fast 9|Slow 1,,,,,").All.Single();

        Assert.Equal(("A, B", 0.25, 0.0), (game.Name, game.CpuRatio, game.GpuRatio));
    }

    [Theory]
    [InlineData("does not know 'unmatched'", "g,G,1,unmatched,,,,,")]
    [InlineData("duplicate id 'g'", "g,G,1,,,,,,", "g,H,1,,,,,,")]
    [InlineData("'x' is not a number", "g,G,x,,,,,,")]
    [InlineData("'' is not a number", "g,G,,,,,,,")]
    [InlineData("column 'cpu_models' is missing", "g,G,1")]
    public void Catalog_RejectsBadRows(string message, params string[] rows) =>
        Assert.Contains(message, Assert.Throws<InvalidDataException>(() => Games(Benchmarks, rows)).Message);

    [Fact]
    public void Catalog_RejectsAMissingFile_AndReadsTheFixture()
    {
        Assert.Throws<InvalidDataException>(() => GameCatalog.FromCsv("no-such-games.csv", Benchmarks));

        var folder = Path.Combine(LocalCatalogFactAttribute.RepoRoot(), "tests", "fixtures", "benchmarks");
        var games = GameCatalog.FromCsv(Path.Combine(folder, GameCatalog.FileName), BenchmarkScores.FromDirectory(folder));
        Assert.Contains(games.All, g => g.Id == "counter-strike-2");
    }
}
