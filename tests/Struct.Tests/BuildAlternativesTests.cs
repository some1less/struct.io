using Microsoft.AspNetCore.Mvc;
using Struct.API.Controllers;
using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Games;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Recommendation.Tasks;
using Struct.BLL.Core.Scoring;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class BuildAlternativesTests
{
    private static readonly TestBenchmarks Benchmarks = new();

    // Invented: the game asks for a 10 GB card.
    private static GameCatalog Games()
    {
        var path = Path.GetTempFileName();
        File.WriteAllLines(path,
            ["id,game,gpu_gain,cpu_models,gpu_models,min_threads,min_vram_gb,min_ram_gb,min_storage_gb", "g,G,1,,,,10,,"]);
        try { return GameCatalog.FromCsv(path, Benchmarks); }
        finally { File.Delete(path); }
    }

    private static BuildAlternatives Service(List<Component> catalog) =>
        new(new StubComponentRepository(catalog), new CompatibilityEngine(TestConfig.Compatibility, TestConfig.Scoring),
            new PerformanceScorer(Benchmarks, TestConfig.Scoring), Benchmarks, TestConfig.Recommendation, TestConfig.Tasks, Games());

    private static Component Gpu(string name, int vram, decimal price, int length = 240) => ComponentBuilder.New(Category.Gpu, name)
        .Price(price).Spec("VRAM", $"{vram}").Spec("TDP", "200").Spec("Length", $"{length}");

    private static Component Cpu(string name, double boost, decimal price) => ComponentBuilder.New(Category.Cpu, name)
        .Price(price).Spec("Socket", "AM5").Spec("MemoryType", "DDR5").Spec("TDP", "65").Spec("Cores", "8").Spec("BoostClock", $"{boost}");

    private static Component Ram(int gb, decimal price) => ComponentBuilder.New(Category.Ram, $"{gb}GB kit")
        .Price(price).Spec("Type", "DDR5").Spec("Capacity", $"{gb}").Spec("Speed", "6000").Spec("Modules", "2");

    private static Component Psu(int watts, decimal price) => ComponentBuilder.New(Category.Psu, $"{watts}W unit")
        .Price(price).Spec("Wattage", $"{watts}").Spec("Efficiency", "80+ Gold");

    private static Component Named(List<Component> catalog, string name) => catalog.Single(c => c.Name == name);

    /// <summary>The ids are set by the repository, so the build is read after the service exists.</summary>
    private static async Task<Dictionary<string, SlotAlternatives>> Ask(List<Component> catalog, List<Component> build,
        Purpose purpose = Purpose.Gaming, string[]? games = null, string[]? tasks = null)
    {
        var service = Service(catalog);
        var slots = await service.ForAsync(new AlternativesRequest
        {
            ComponentIds = build.Select(p => p.Id).ToArray(), Purpose = purpose, Games = games ?? [], Tasks = tasks ?? []
        });
        return slots.ToDictionary(s => s.Category);
    }

    private static PartAlternative Row(SlotAlternatives slot, Component part) => slot.Parts.Single(r => r.ComponentId == part.Id);

    private static int[] Ids(params Component[] parts) => parts.Select(p => p.Id).ToArray();

    [Fact]
    public async Task ASlot_ListsEveryPricedPart_CheapestFirst_WithFitAndNewTotal()
    {
        var build = CatalogFactory.FullCoherentCatalog(); // 7250 zł, the RTX 4070 at 2600
        var tooLong = Gpu("long card", 16, 3000, length: 400);
        var cheap = Gpu("cheap card", 8, 1200);
        var priceless = Gpu("priceless card", 8, 0);

        var slots = await Ask([.. build, tooLong, cheap, priceless], build);

        Assert.Equal(["Cpu", "Gpu", "Ram", "Psu", "Motherboard", "Ssd", "Cooler", "Case"], slots.Keys);
        var current = Named(build, "NVIDIA RTX 4070");
        var gpu = slots["Gpu"];
        Assert.Equal(Ids(cheap, current, tooLong), gpu.Parts.Select(r => r.ComponentId));

        var fits = Row(gpu, cheap);
        Assert.True(fits.IsCompatible);
        Assert.Empty(fits.Violations);
        Assert.Equal(5850m, fits.NewTotalPrice);
        Assert.Equal(0.577, fits.PerformanceScore); // √(8/24)
        Assert.Equal(ScoreSource.Benchmark, fits.ScoreSource);

        var doesNotFit = Row(gpu, tooLong);
        Assert.False(doesNotFit.IsCompatible);
        Assert.StartsWith("Clearance issue", Assert.Single(doesNotFit.Violations));
        AssertConflict(doesNotFit, ViolationCode.GpuLength, ["Gpu", "Case"], 400, 360);
        Assert.Empty(fits.Conflicts);
        Assert.Equal(7650m, doesNotFit.NewTotalPrice);
    }

    private static void AssertConflict(PartAlternative row, ViolationCode code, string[] slots, double? needs, double? has)
    {
        var conflict = Assert.Single(row.Conflicts);
        Assert.Equal(code, conflict.Code);
        Assert.Equal(slots, conflict.Slots);
        Assert.Equal((needs, has), (conflict.Needs, conflict.Has));
    }

    [Fact]
    public async Task ARow_HasTheWattsOfTheBuildWithThatPart_AndNoneWithoutAPsu()
    {
        var build = CatalogFactory.FullCoherentCatalog(); // 120 W CPU, 200 W card, 750 W PSU
        Component hungry = ComponentBuilder.New(Category.Gpu, "hungry card").Price(5000).Spec("TDP", "451").Spec("Length", "240");

        var slots = await Ask([.. build, hungry], build);

        Assert.Equal(808, Row(slots["Gpu"], hungry).RequiredWatts); // (120 + 451 + 50) * 1.3, rounded up
        Assert.Equal(481, Row(slots["Psu"], Named(build, "Corsair RM750e")).RequiredWatts);

        var noPsu = await Ask([.. build, hungry], build.Where(p => p.Category != Category.Psu).ToList());

        Assert.Null(Row(noPsu["Gpu"], hungry).RequiredWatts);
        Assert.Equal(481, Row(noPsu["Psu"], Named(build, "Corsair RM750e")).RequiredWatts);
    }

    [Fact]
    public async Task Nearest_AreTheTwoStepsBelowAndAbove_NotCopiesAndNotWeakerDearerParts()
    {
        var build = CatalogFactory.FullCoherentCatalog(); // 12 GB at 2600
        var (c6, c8, c8Copy, c10) = (Gpu("6", 6, 900), Gpu("8", 8, 1200), Gpu("8 other brand", 8, 1300), Gpu("10", 10, 2000));
        var (weaker, c16, c16Weaker) = (Gpu("8 dearer", 8, 2800), Gpu("16", 16, 3000), Gpu("14", 14, 3200));
        var (c16Copy, c20, c24) = (Gpu("16 other brand", 16, 3400), Gpu("20", 20, 4000), Gpu("24", 24, 6000));

        var slots = await Ask([.. build, c6, c8, c8Copy, c10, weaker, c16, c16Weaker, c16Copy, c20, c24], build);

        Assert.Equal(Ids(c8, c10, c16, c20), slots["Gpu"].NearestIds);
        Assert.Contains(slots["Gpu"].Parts, r => r.ComponentId == Named(build, "NVIDIA RTX 4070").Id);
    }

    [Theory]
    [InlineData(10, 2350, true)]   // 9.6 % cheaper, 8.8 % fewer points
    [InlineData(10, 2400, false)]  // 7.7 % cheaper, 8.8 % fewer points
    [InlineData(16, 2500, true)]   // cheaper and better
    [InlineData(14, 5500, true)]   // 19.6 % of the price per extra point
    [InlineData(14, 5700, false)]  // 20.9 %
    [InlineData(16, 8268, true)]   // exactly a fifth per extra point
    public async Task Nearest_AreWorthTheirPrice(int vram, decimal price, bool offered)
    {
        var build = CatalogFactory.FullCoherentCatalog(); // 12 GB at 2600, shown as 70.7 points
        var card = Gpu("other card", vram, price);

        var slots = await Ask([.. build, card], build);

        Assert.Equal(offered ? Ids(card) : [], slots["Gpu"].NearestIds);
    }

    [Fact]
    public async Task APartThatIsNotWorthIt_LeavesItsPlaceToTheNextStep()
    {
        var build = CatalogFactory.FullCoherentCatalog(); // 12 GB at 2600
        var (c2, c4, c8) = (Gpu("2", 2, 500), Gpu("4", 4, 1000), Gpu("8", 8, 2550));
        var (c13, c20, c24) = (Gpu("13", 13, 5000), Gpu("20", 20, 6000), Gpu("24", 24, 9000));

        var slots = await Ask([.. build, c2, c4, c8, c13, c20, c24], build);

        Assert.Equal(Ids(c2, c4, c20, c24), slots["Gpu"].NearestIds);
    }

    [Fact]
    public async Task AnEmptySlot_HasTheTwoCheapestSteps_AndAddsThePriceToTheTotal()
    {
        var all = CatalogFactory.FullCoherentCatalog();
        var (c6, c6Copy, c8, c10) = (Gpu("6", 6, 900), Gpu("6 other brand", 6, 950), Gpu("8", 8, 1200), Gpu("10", 10, 2000));
        var build = all.Where(c => c.Category != Category.Gpu).ToList(); // 4650 zł

        var slots = await Ask([.. all, c6, c6Copy, c8, c10], build);

        Assert.Equal(Ids(c6, c8), slots["Gpu"].NearestIds);
        Assert.Equal(5550m, Row(slots["Gpu"], c6).NewTotalPrice);
    }

    [Fact]
    public async Task AnHdd_IsARowOfTheDriveSlot_ButNeverNearest()
    {
        var build = CatalogFactory.FullCoherentCatalog();
        Component hdd = ComponentBuilder.New(Category.Hdd, "big disk").Price(100).Spec("Capacity", "2000");

        var slots = await Ask([.. build, hdd], build);

        Assert.True(Row(slots["Ssd"], hdd).IsCompatible);
        Assert.Empty(slots["Ssd"].NearestIds);
    }

    [Fact]
    public async Task AFloor_APickedGame_AndThePsuCap_KeepAPartOutOfNearest_NotOutOfTheRows()
    {
        var build = CatalogFactory.FullCoherentCatalog();
        var (ram8, ram16) = (Ram(8, 100), Ram(16, 200));
        var (gpu8, gpu10) = (Gpu("8", 8, 1200), Gpu("10", 10, 2000));
        var (psu500, psu1500) = (Psu(500, 200), Psu(1500, 460));

        var slots = await Ask([.. build, ram8, ram16, gpu8, gpu10, psu500, psu1500], build, games: ["g"]);

        Assert.Equal(Ids(ram16), slots["Ram"].NearestIds);
        Assert.Equal(Ids(gpu10), slots["Gpu"].NearestIds);
        Assert.Equal(Ids(psu500), slots["Psu"].NearestIds);
        Assert.All([Row(slots["Ram"], ram8), Row(slots["Gpu"], gpu8), Row(slots["Psu"], psu1500)], r => Assert.True(r.IsCompatible));
    }

    [Fact]
    public async Task Nearest_Psus_AreStepsByWattage_NotCopiesAndNotWeakerDearerParts()
    {
        var build = CatalogFactory.FullCoherentCatalog(); // 750 W at 450, the build needs about 480 W
        var tooWeak = Psu(300, 100);
        var (w500, w550, w550Copy) = (Psu(500, 200), Psu(550, 300), Psu(550, 350));
        var (weaker, same, w800, w850, w900) = (Psu(650, 480), Psu(750, 490), Psu(800, 500), Psu(850, 600), Psu(900, 700));

        var slots = await Ask([.. build, tooWeak, w500, w550, w550Copy, weaker, same, w800, w850, w900], build);

        Assert.Equal(Ids(w500, w550, w800, w850), slots["Psu"].NearestIds);
        Assert.False(Row(slots["Psu"], tooWeak).IsCompatible);
    }

    [Fact]
    public async Task ADearerPart_MustBeatACurrentOne_TheRecommenderWouldNotOffer()
    {
        var oversized = Psu(1500, 450);
        var build = CatalogFactory.WithoutCategory(Category.Psu).Append(oversized).ToList();
        var (w500, w800) = (Psu(500, 200), Psu(800, 500));

        var slots = await Ask([.. build, w500, w800], build);

        Assert.Equal(Ids(w500), slots["Psu"].NearestIds);
    }

    [Fact]
    public async Task Nearest_ComparesThePointsThePageShows()
    {
        // Shown as 0.785 and 0.786: 79 points both on the page.
        Component Card(string vram, decimal price) => ComponentBuilder.New(Category.Gpu, $"{vram} GB").Price(price)
            .Spec("VRAM", vram).Spec("TDP", "200").Spec("Length", "240");
        var (current, samePoints) = (Card("14.78", 2600), Card("14.83", 2700));
        var build = CatalogFactory.WithoutCategory(Category.Gpu).Append(current).ToList();

        var slots = await Ask([.. build, samePoints], build);

        Assert.Empty(slots["Gpu"].NearestIds);
    }

    [Fact]
    public async Task ACardPassMarkDoesNotKnow_IsNeverNearest()
    {
        var build = CatalogFactory.FullCoherentCatalog();
        var unmatched = Gpu("unmatched card", 24, 900);

        var slots = await Ask([.. build, unmatched], build);

        Assert.True(Row(slots["Gpu"], unmatched).IsCompatible);
        Assert.Empty(slots["Gpu"].NearestIds);
    }

    [Fact]
    public async Task AnOfficeTask_ScoresTheRowsAsOffice()
    {
        var build = CatalogFactory.FullCoherentCatalog();

        var slots = await Ask(build, build, Purpose.Work, tasks: ["office"]);

        Assert.Equal(0.913, Row(slots["Cpu"], Named(build, "AMD Ryzen 7 7800X3D")).PerformanceScore); // √(5/6), single thread
    }

    [Fact]
    public async Task WithoutACard_ACpuWithoutGraphicsDoesNotFit_AndAnOfficeBuildHasNoNearestCard()
    {
        var all = CatalogFactory.FullCoherentCatalog();
        var (withGraphics, without) = (Cpu("AMD Ryzen 5 7600", 4, 900), Cpu("AMD Ryzen 5 7500F", 5, 700));
        var build = all.Where(c => c.Category != Category.Gpu).ToList();

        var slots = await Ask([.. all, withGraphics, without], build, Purpose.Work, tasks: ["office"]);

        var row = Row(slots["Cpu"], without);
        Assert.False(row.IsCompatible);
        Assert.Equal("No picture: this CPU has no graphics of its own, and the build has no graphics card.", Assert.Single(row.Violations));
        AssertConflict(row, ViolationCode.NoGraphics, ["Cpu", "Gpu"], null, null);
        Assert.Equal(Ids(withGraphics), slots["Cpu"].NearestIds);
        Assert.NotEmpty(slots["Gpu"].Parts);
        Assert.Empty(slots["Gpu"].NearestIds);
    }

    [Fact]
    public async Task WithACard_ACpuWithoutGraphicsFits()
    {
        var build = CatalogFactory.FullCoherentCatalog();
        var without = Cpu("AMD Ryzen 5 7500F", 5, 700);

        var slots = await Ask([.. build, without], build, Purpose.Work, tasks: ["office"]);

        Assert.True(Row(slots["Cpu"], without).IsCompatible);
    }

    [Theory]
    [InlineData("", Purpose.Gaming, null, null, "cannot be empty")]
    [InlineData("999", Purpose.Gaming, null, null, "does not exist")]
    [InlineData("1,9", Purpose.Gaming, null, null, "compete for the Cpu slot")]
    [InlineData("1,10", Purpose.Gaming, null, null, "not compatible: Socket mismatch")]
    [InlineData("1", Purpose.Gaming, "nope", null, "Unknown game 'nope'")]
    [InlineData("1", Purpose.Work, "nope", null, "only for the Gaming purpose")]
    [InlineData("1", Purpose.Work, null, "nope", "Unknown task 'nope'")]
    [InlineData("1", Purpose.Gaming, null, "office", "only for the Work purpose")]
    public async Task Alternatives_RejectsARequestItCannotServe(string ids, Purpose purpose, string? game, string? task, string message)
    {
        // Ids 1 to 8 are the coherent build, 9 a second CPU, 10 a board of another socket.
        List<Component> catalog =
        [
            .. CatalogFactory.FullCoherentCatalog(), Cpu("second", 5, 900),
            ComponentBuilder.New(Category.Motherboard, "other board").Price(500).Spec("Socket", "LGA1700")
        ];
        var controller = new AlgorithmsController(null!, null!, null!, TestConfig.Recommendation, new GameBudgets(), new TaskBudgets(),
            Service(catalog));

        var response = await controller.Alternatives(new AlternativesRequest
        {
            ComponentIds = ids.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray(),
            Purpose = purpose,
            Games = game == null ? [] : [game],
            Tasks = task == null ? [] : [task]
        });

        var body = Assert.IsType<BadRequestObjectResult>(response).Value!;
        Assert.Contains(message, (string)body.GetType().GetProperty("Message")!.GetValue(body)!);
    }
}
