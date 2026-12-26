using System.Globalization;
using Mapster;
using Microsoft.AspNetCore.Mvc;
using Struct.API.Controllers;
using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Games;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Recommendation.Tasks;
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
    public async Task PinAndTooSmallABudget_MinBudgetPaysForTheGamesMinimumsToo()
    {
        var catalog = CatalogFactory.FullCoherentCatalog(); // 7250 zł, the 12 GB card at 2600
        catalog.Add(Gpu("16GB card", 16, 5000));
        var engine = Engine(new StubComponentRepository(catalog), Games(Benchmarks, "g,G,1,,,,16,,"), Engines.Recommendation(catalog));
        Task<RecommendationResult> Ask(decimal budget) => engine.GenerateRecommendationAsync(
            new RecommendationRequest { Budget = budget, Games = ["g"], PinnedComponentIds = [3] });

        var partial = await Ask(3000);

        Assert.False(partial.IsSuccess);
        Assert.Equal(9700m, partial.MinBudget);
        var complete = await Ask(9700);
        Assert.True(complete.IsSuccess, complete.Message);
        Assert.Empty(complete.UnmetGames);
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

    // Every slot but CPU, GPU and RAM, one part each: 2350 zł.
    private static List<Component> Rest() => CatalogFactory.FullCoherentCatalog()
        .Where(c => c.Category is not (Category.Cpu or Category.Gpu or Category.Ram)).ToList();

    private static Component Cpu(string name, double boost, decimal price, int threads = 16, string socket = "AM5") =>
        ComponentBuilder.New(Category.Cpu, name).Price(price).Spec("Socket", socket).Spec("MemoryType", "DDR5").Spec("TDP", "65")
            .Spec("Cores", "8").Spec("Threads", $"{threads}").Spec("BoostClock", boost.ToString(CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("a", "fast cpu", "small card")]
    [InlineData("b", "slow cpu", "big card")]
    public async Task Gain_DecidesWhetherTheMoneyGoesToTheCpuOrTheGpu(string id, string cpu, string gpu)
    {
        var others = Rest();
        Component slow = Cpu("slow cpu", 3, 900), fast = Cpu("fast cpu", 5.4, 1900), ram = Ram(32, 500),
            small = Gpu("small card", 12, 1000), big = Gpu("big card", 22, 2000);
        var repository = new StubComponentRepository([.. others, slow, fast, ram, small, big]);
        var today = Build([.. others, slow, small, ram]);
        // One upgrade is affordable, not both.
        var budget = others.Sum(c => c.Price) + 500 + 900 + 1000 + 1000;

        var result = await Engine(repository, Games(Benchmarks, "a,A,0,,,,,,", "b,B,1,,,,,,"), new Fixed(today))
            .GenerateRecommendationAsync(Request(budget, id));

        Assert.Equal((cpu, gpu), (Chosen(result, Category.Cpu), Chosen(result, Category.Gpu)));
    }

    [Fact]
    public async Task APartBelowTheMinimums_IsNotPicked()
    {
        var others = Rest();
        Component old = Cpu("old", 2, 500, threads: 4), fewThreads = Cpu("few threads", 6, 1000, threads: 8),
            manyThreads = Cpu("many threads", 4, 1000), card = Gpu("card", 12, 1000), ram = Ram(32, 500);
        var repository = new StubComponentRepository([.. others, old, fewThreads, manyThreads, card, ram]);

        var result = await Engine(repository, Games(Benchmarks, "g,G,0,,,16,,,"), new Fixed(Build([.. others, old, card, ram])))
            .GenerateRecommendationAsync(Request(12000, "g"));

        Assert.Equal("many threads", Chosen(result, Category.Cpu));
    }

    [Fact]
    public async Task GamesThatDoNotFitTogether_GetACompleteBuildWithTodaysRam()
    {
        var others = Rest();
        Component old = Cpu("old cpu", 2, 500), slow = Cpu("slow cpu", 3, 900), big = Ram(32, 1000), little = Ram(16, 100),
            small = Gpu("small card", 12, 1000), large = Gpu("big card", 22, 2000);
        var repository = new StubComponentRepository([.. others, old, slow, big, little, small, large]);
        // Each game fits alone; the big card and 32 GB together do not.
        var budget = others.Sum(c => c.Price) + 900 + 2000 + 100;

        var result = await Engine(repository, Games(Benchmarks, "card,C,1,,,,22,,", "ram,R,1,,,,,32,"),
            new Fixed(Build([.. others, old, small, big]))).GenerateRecommendationAsync(Request(budget, "card", "ram"));

        Assert.True(result.IsSuccess);
        Assert.Equal(("slow cpu", "32GB kit"), (Chosen(result, Category.Cpu), Chosen(result, Category.Ram)));
        Assert.Equal(["card"], result.UnmetGames);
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
    public async Task APinnedWeakPart_DoesNotCountAgainstTheSteeredBuild()
    {
        var others = Rest();
        Component cpu = Cpu("cpu", 5, 1000), weak = Gpu("weak card", 8, 1000), little = Ram(16, 100), big = Ram(32, 500);
        var repository = new StubComponentRepository([.. others, cpu, weak, little, big]);
        var today = Build([.. others, cpu, weak, little]);
        today.Slots.Single(s => s.Category == "Gpu").IsPinned = true;
        var request = Request(12000, "g");
        request.PinnedComponentIds = [weak.Id];

        // CPU and GPU are the same in both builds: only the free RAM decides.
        var result = await Engine(repository, Games(Benchmarks, "g,G,1,,,,16,32,"), new Fixed(today))
            .GenerateRecommendationAsync(request);

        Assert.Equal(("weak card", "32GB kit"), (Chosen(result, Category.Gpu), Chosen(result, Category.Ram)));
        Assert.Equal(["g"], result.UnmetGames);
    }

    [Fact]
    public async Task TodayIncomplete_TheCompleteSteeredBuildIsShown()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        var repository = new StubComponentRepository(catalog);
        var today = Build(catalog.Where(c => c.Category != Category.Case).ToArray());
        today.IsSuccess = false;

        var result = await Engine(repository, Games(Benchmarks, "g,G,1,,,,,,"), new Fixed(today))
            .GenerateRecommendationAsync(Request(12000, "g"));

        Assert.True(result.IsSuccess);
        Assert.Equal(8, result.Slots.Count);
    }

    [Fact]
    public async Task AnEmptySlotTheGameNeeds_MakesItUnmet()
    {
        var catalog = CatalogFactory.WithoutCategory(Category.Gpu);
        var repository = new StubComponentRepository(catalog);

        var result = await Engine(repository, Games(Benchmarks, "needs,N,1,,,,8,,", "any,A,1,,,,,,"), Engines.Recommendation(catalog))
            .GenerateRecommendationAsync(Request(12000, "needs", "any"));

        Assert.False(result.IsSuccess);
        Assert.Equal(["needs"], result.UnmetGames);
    }

    private static async Task<(GameBudgets Budgets, IReadOnlyList<string> LeftOut)> Budgets(StubComponentRepository repository, GameCatalog games)
    {
        var budgets = new GameBudgets();
        var leftOut = await budgets.ComputeAsync(games, repository, Compatibility, Benchmarks, TestConfig.Recommendation);
        return (budgets, leftOut);
    }

    [Fact]
    public async Task MinBudget_IsTheCheapestCompleteBuild_NotTheFirstFound()
    {
        var others = Rest().Where(c => c.Category != Category.Motherboard).ToList(); // 1550 zł
        Component Board(string socket, decimal price) => ComponentBuilder.New(Category.Motherboard, socket + " board").Price(price)
            .Spec("Socket", socket).Spec("RamType", "DDR5").Spec("FormFactor", "ATX");
        // The cheaper CPU needs the dear board: 2900 for that pair, 1700 for the other.
        var repository = new StubComponentRepository([.. others, Cpu("am5", 5, 900), Board("AM5", 2000),
            Cpu("am4", 5, 1200, socket: "AM4"), Board("AM4", 500),
            Gpu("card", 12, 1000), Gpu("dear card", 16, 3000), Ram(32, 200), Ram(64, 900)]);

        var (budgets, leftOut) = await Budgets(repository, Games(Benchmarks, "g,G,1,,,,12,,", "never,N,1,,,,48,,"));

        Assert.Equal(4500, Assert.Single(budgets.Games).MinBudget); // 1550 + 1700 + 1000 + 200 = 4450
        Assert.Equal(["never"], leftOut);
    }

    [Fact]
    public async Task MinBudget_IsNeverBelowTheEnginesMinimum()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.ForEach(c => c.Price = 1);

        var (budgets, _) = await Budgets(new StubComponentRepository(catalog), Games(Benchmarks, "g,G,1,,,,,,"));

        Assert.Equal(TestConfig.Recommendation.MinBudget, Assert.Single(budgets.Games).MinBudget);
    }

    [Fact]
    public async Task MinBudget_APartNothingFits_DoesNotStallTheSearch()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        foreach (var part in catalog.Where(c => c.Category is Category.Ram or Category.Psu or Category.Ssd or Category.Case).ToList())
            catalog.AddRange(Enumerable.Range(0, 80).Select(_ => new Component
                { Name = part.Name, Brand = part.Brand, Category = part.Category, Price = part.Price, TechnicalSpecs = part.TechnicalSpecs }));
        // The cheapest CPU and its board have a socket no cooler supports.
        catalog.Add(Cpu("odd cpu", 5, 1, socket: "NEW"));
        catalog.Add(ComponentBuilder.New(Category.Motherboard, "odd board").Price(1).Spec("Socket", "NEW").Spec("RamType", "DDR5"));
        var repository = new StubComponentRepository(catalog);
        var games = Games(Benchmarks, "g,G,1,,,,,,");

        var (budgets, _) = await Task.Run(() => Budgets(repository, games)).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Single(budgets.Games);
    }

    [Fact]
    public async Task Config_ListsTheGames()
    {
        var repository = new StubComponentRepository(CatalogFactory.FullCoherentCatalog());
        var (budgets, _) = await Budgets(repository, Games(Benchmarks, "g,G,1,,,,,,"));

        var response = new ConfigController(TestConfig.Recommendation, TestConfig.Objective, budgets, new TaskBudgets()).Get();

        var body = Assert.IsType<OkObjectResult>(response).Value!;
        var games = (IReadOnlyList<GameBudget>)body.GetType().GetProperty("Games")!.GetValue(body)!;
        Assert.Equal("g", Assert.Single(games).Id);
    }

    [Theory]
    [InlineData("g", Purpose.Work, 12000, "Gaming")]
    [InlineData("nope", Purpose.Gaming, 12000, "Unknown game 'nope'")]
    [InlineData("g", Purpose.Gaming, 7000, "G needs a budget of at least 7")]
    public async Task Recommend_RejectsGamesItCannotServe(string id, Purpose purpose, int budget, string message)
    {
        var repository = new StubComponentRepository(CatalogFactory.FullCoherentCatalog());
        var (budgets, _) = await Budgets(repository, Games(Benchmarks, "g,G,1,,,,,,"));
        var controller = new AlgorithmsController(null!, null!, null!, TestConfig.Recommendation, budgets, new TaskBudgets(), null!);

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
