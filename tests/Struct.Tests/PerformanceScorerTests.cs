using Struct.BLL.Core;
using Struct.BLL.Core.Scoring;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;
using Struct.Evaluation;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class PerformanceScorerTests
{
    private sealed class FakeBenchmarks(Dictionary<BenchmarkMetric, double> ratios) : IBenchmarkProvider
    {
        public double? Ratio(Component component, BenchmarkMetric metric) =>
            ratios.TryGetValue(metric, out var r) ? r : null;
    }

    private static PerformanceScorer Scorer(Dictionary<BenchmarkMetric, double>? ratios = null) => new(new FakeBenchmarks(ratios ?? new()), TestConfig.Scoring);

    private static Component Part(Category category) => ComponentBuilder.New(category, "anything");

    [Fact]
    public void Cpu_Work_UsesMultiThread_GamingAndOffice_UseSingleThread()
    {
        var scorer = Scorer(new() { [BenchmarkMetric.CpuMultiThread] = 0.25, [BenchmarkMetric.CpuSingleThread] = 0.81 });
        Assert.Equal(0.25, scorer.CalculateScore(Part(Category.Cpu), Purpose.Work), precision: 6);
        Assert.Equal(0.81, scorer.CalculateScore(Part(Category.Cpu), Purpose.Gaming), precision: 6);
        Assert.Equal(0.81, scorer.CalculateScore(Part(Category.Cpu), Purpose.Office), precision: 6);
        Assert.Equal(0.9, PerformanceScorer.Display(0.81), precision: 6);
    }

    [Fact]
    public void Cpu_Gaming_WithoutSingleThreadRatio_ScoresZero_NotTheMultiThreadRatio() =>
        Assert.Equal(0, Scorer(new() { [BenchmarkMetric.CpuMultiThread] = 0.5 }).CalculateScore(Part(Category.Cpu), Purpose.Gaming));

    [Theory]
    [InlineData(Purpose.Gaming, 0.7)]
    [InlineData(Purpose.Office, 0.7)]
    [InlineData(Purpose.Work, 0.7)]
    public void Gpu_ScoresEveryPurpose(Purpose purpose, double expected) =>
        Assert.Equal(expected, Scorer(new() { [BenchmarkMetric.Gpu] = 0.7 }).CalculateScore(Part(Category.Gpu), purpose), precision: 6);

    private static Component Kit(string capacity, string speed) =>
        ComponentBuilder.New(Category.Ram, "kit").Spec("Capacity", capacity).Spec("Speed", speed);

    [Fact]
    public void Ram_ScoresCapacityOnALogScale_UpToEnoughForThePurpose()
    {
        var scorer = Scorer();
        foreach (var purpose in Enum.GetValues<Purpose>())
        {
            // 0.8 × cap + 0.2 × speed at 6400 MHz (speed 1); cap is 0.2 / 0.4 / 0.6 for 16 / 32 / 64 GB
            Assert.Equal(0.8 * 0.2 + 0.2, scorer.CalculateScore(Kit("16", "6400"), purpose), precision: 6);
            Assert.Equal(0.8 * 0.4 + 0.2, scorer.CalculateScore(Kit("32", "6400"), purpose), precision: 6);
            double most = purpose == Purpose.Work ? 0.6 : 0.4;
            Assert.Equal(0.8 * most + 0.2, scorer.CalculateScore(Kit("64", "6400"), purpose), precision: 6);
            Assert.Equal(0.8 * most + 0.2, scorer.CalculateScore(Kit("256", "9000"), purpose), precision: 6);
            Assert.Equal(0.2 * 0.5, scorer.CalculateScore(Kit("8", "3200"), purpose), precision: 6);
        }
    }

    [Fact]
    public void Ram_MissingSpecs_ScoreZeroForThatTerm_AndNeverThrow()
    {
        var scorer = Scorer();
        Assert.Equal(0.2, scorer.CalculateScore(ComponentBuilder.New(Category.Ram, "k").Spec("Speed", "6400"), Purpose.Work), precision: 6);
        Assert.Equal(0.8 * 0.4, scorer.CalculateScore(ComponentBuilder.New(Category.Ram, "k").Spec("Capacity", "32"), Purpose.Work), precision: 6);
        Assert.Equal(0, scorer.CalculateScore(Part(Category.Ram), Purpose.Gaming));
        Assert.Equal(scorer.CalculateScore(Kit("32", "6000"), Purpose.Work), scorer.CalculateScore(Kit("32", "DDR5-6000"), Purpose.Work), precision: 6);
    }

    private static Component Drive(Category category, string type, string gb, string mark = "") =>
        ComponentBuilder.New(category, "drive").Spec("Type", type).Spec("Capacity", gb).Spec("DiskMark", mark);

    [Fact]
    public void Storage_WeighsSpeedAndCapacity_ByPurpose()
    {
        var scorer = Scorer();
        var fast2Tb = Drive(Category.Ssd, "SSD", "2000", "40000");
        var slow1Tb = Drive(Category.Ssd, "SSD", "1000", "4000");
        double fastSpeed = Math.Log2(40000 / 1000.0) / Math.Log2(90), slowSpeed = Math.Log2(4000 / 1000.0) / Math.Log2(90);
        double cap2Tb = Math.Log2(2000 / 250.0) / 7, cap1Tb = Math.Log2(1000 / 250.0) / 7;

        Assert.Equal(0.7 * fastSpeed + 0.3 * cap2Tb, scorer.CalculateScore(fast2Tb, Purpose.Gaming), precision: 6);
        Assert.Equal(0.3 * fastSpeed + 0.7 * cap2Tb, scorer.CalculateScore(fast2Tb, Purpose.Work), precision: 6);
        Assert.Equal(0.7 * slowSpeed + 0.3 * cap1Tb, scorer.CalculateScore(slow1Tb, Purpose.Office), precision: 6);
        foreach (var purpose in Enum.GetValues<Purpose>())
            Assert.True(scorer.CalculateScore(fast2Tb, purpose) > scorer.CalculateScore(slow1Tb, purpose));
    }

    [Fact]
    public void Storage_Hdd_HasZeroSpeed_AndScoresCapacityOnly_InTheHddCategoryToo()
    {
        var scorer = Scorer();
        var hdd = Drive(Category.Hdd, "HDD", "4000");

        Assert.Equal(0.3 * Math.Log2(4000 / 250.0) / 7, scorer.CalculateScore(hdd, Purpose.Gaming), precision: 6);
        Assert.Equal(0.7 * Math.Log2(4000 / 250.0) / 7, scorer.CalculateScore(hdd, Purpose.Work), precision: 6);
    }

    [Fact]
    public void Storage_SameInterfaceAndCapacity_RanksByDiskMark()
    {
        double Score(string mark) => Scorer().CalculateScore(ComponentBuilder.New(Category.Ssd, "d")
            .Spec("Interface", "PCIe NVMe 4.0 x4").Spec("Capacity", "1000").Spec("DiskMark", mark), Purpose.Gaming);

        Assert.True(Score("40000") > Score("20000"));
    }

    [Fact]
    public void Storage_AboveEnoughSpeedAndCapacity_ScoresNoMore()
    {
        double Score(string gb, string mark) => Scorer().CalculateScore(Drive(Category.Ssd, "SSD", gb, mark), Purpose.Gaming);

        Assert.Equal(Score("4000", "40000"), Score("8000", "80000"));
        Assert.True(Score("4000", "40000") > Score("4000", "39000"));
        Assert.True(Score("4000", "40000") > Score("3900", "40000"));
    }

    [LocalCatalogFact]
    public void RealCatalog_EverySsd_HasADiskMark()
    {
        var catalog = EvaluationSetup.FromRepo(LocalCatalogFactAttribute.RepoRoot(), "data/clean_database.json").Catalog;

        Assert.All(catalog.Where(c => c.Category == Category.Ssd),
            c => Assert.True(SpecReader.GetNumber(c.TechnicalSpecs, Spec.DiskMark, 0) > 0, c.Name));
    }

    [Fact]
    public void Storage_MissingDiskMark_HasZeroSpeed_AndCapacityIsCapped()
    {
        var scorer = Scorer();
        Assert.Equal(0.3 * Math.Log2(1000 / 250.0) / 7, scorer.CalculateScore(Drive(Category.Ssd, "SSD", "1000"), Purpose.Gaming), precision: 6);
        Assert.Equal(0.3 * Math.Log2(4000 / 250.0) / 7, scorer.CalculateScore(ComponentBuilder.New(Category.Ssd, "d").Spec("Capacity", "64000"), Purpose.Gaming), precision: 6);
        Assert.Equal(0, scorer.CalculateScore(Part(Category.Ssd), Purpose.Gaming));
    }

    private static Component Air(string height) => ComponentBuilder.New(Category.Cooler, "c").Spec("WaterCooled", "False").Spec("Height", height);
    private static Component Aio(string radiator) => ComponentBuilder.New(Category.Cooler, "c").Spec("WaterCooled", "True").Spec("RadiatorSize", radiator);

    [Theory]
    [InlineData("99", 1)]
    [InlineData("100", 2)]
    [InlineData("149", 2)]
    [InlineData("150", 3)]
    [InlineData("169", 3)]
    public void Cooler_Air_ClassComesFromHeight(string height, int expectedClass)
    {
        Assert.Equal(expectedClass, CoolerClass.Of(Air(height), TestConfig.Scoring.Cooler));
        Assert.Equal(expectedClass / 5.0, Scorer().CalculateScore(Air(height), Purpose.Gaming), precision: 6);
    }

    [Theory]
    [InlineData("120", 3)]
    [InlineData("240", 4)]
    [InlineData("280", 4)]
    [InlineData("360", 5)]
    [InlineData("420", 5)]
    public void Cooler_Water_ClassComesFromRadiator(string radiator, int expectedClass) =>
        Assert.Equal(expectedClass / 5.0, Scorer().CalculateScore(Aio(radiator), Purpose.Work), precision: 6);

    [Fact]
    public void Cooler_MissingSpec_HasNoClass_AndScoresZero()
    {
        var bounds = TestConfig.Scoring.Cooler;
        Assert.Null(CoolerClass.Of(ComponentBuilder.New(Category.Cooler, "c"), bounds));
        Assert.Null(CoolerClass.Of(ComponentBuilder.New(Category.Cooler, "c").Spec("WaterCooled", "True"), bounds));
        Assert.Equal(0, Scorer().CalculateScore(ComponentBuilder.New(Category.Cooler, "c").Spec("WaterCooled", "False"), Purpose.Gaming));
    }

    [Fact]
    public void Motherboard_ScoresMaxRamAndSlots()
    {
        var scorer = Scorer();
        Component Board(string? maxRam, string? slots) =>
            ComponentBuilder.New(Category.Motherboard, "b").Spec("MaxRam", maxRam ?? "").Spec("RamSlots", slots ?? "");

        Assert.Equal(1.0, scorer.CalculateScore(Board("256", "4"), Purpose.Gaming), precision: 6);
        Assert.Equal(1.0, scorer.CalculateScore(Board("512", "8"), Purpose.Gaming), precision: 6);
        Assert.Equal(0.5 * (1.0 / 3) + 0.5 * 0.5, scorer.CalculateScore(Board("64", "2"), Purpose.Work), precision: 6);
        Assert.Equal(0.5 * 0.5, scorer.CalculateScore(Board(null, "2"), Purpose.Work), precision: 6);
        Assert.Equal(0, scorer.CalculateScore(Part(Category.Motherboard), Purpose.Office));
    }

    [Fact]
    public void Case_ScoresGpuLengthAndCoolerHeight_CappedAtTheReference()
    {
        var scorer = Scorer();
        Component Chassis(string gpu, string cooler) =>
            ComponentBuilder.New(Category.Case, "c").Spec("MaxGpuLength", gpu).Spec("MaxCoolerHeight", cooler);

        Assert.Equal(1.0, scorer.CalculateScore(Chassis("360", "170"), Purpose.Gaming), precision: 6);
        Assert.Equal(1.0, scorer.CalculateScore(Chassis("500", "300"), Purpose.Gaming), precision: 6);
        Assert.Equal(0.5 * 0.5 + 0.5 * 0.5, scorer.CalculateScore(Chassis("180", "85"), Purpose.Work), precision: 6);
        Assert.Equal(0.5 * 0.5, scorer.CalculateScore(ComponentBuilder.New(Category.Case, "c").Spec("MaxGpuLength", "180"), Purpose.Work), precision: 6);
    }

    [Theory]
    [InlineData(nameof(RamScoringSettings))]
    [InlineData(nameof(StorageScoringSettings))]
    [InlineData(nameof(CoolerScoringSettings))]
    [InlineData(nameof(BoardScoringSettings))]
    [InlineData(nameof(CaseScoringSettings))]
    [InlineData("GamingFullCreditCores")]
    public void ScoringSettings_Validated_ThrowsOnAMissingSection(string section)
    {
        var shipped = TestConfig.Scoring;
        var broken = section switch
        {
            nameof(RamScoringSettings) => shipped with { Ram = new() },
            nameof(StorageScoringSettings) => shipped with { Storage = new() },
            nameof(CoolerScoringSettings) => shipped with { Cooler = new() },
            nameof(BoardScoringSettings) => shipped with { Board = new() },
            nameof(CaseScoringSettings) => shipped with { Case = new() },
            _ => shipped with { GamingFullCreditCores = 0 }
        };

        Assert.Throws<InvalidOperationException>(() => broken.Validated());
    }

    [Fact]
    public void ScoringSettings_Validated_ThrowsOnIncompleteOrInconsistentValues()
    {
        var shipped = TestConfig.Scoring;
        Assert.Throws<InvalidOperationException>(() => (shipped with { Storage = shipped.Storage with { SpeedShare = new() { [Purpose.Gaming] = 0.7 } } }).Validated());
        Assert.Throws<InvalidOperationException>(() => (shipped with { Storage = shipped.Storage with { HddDiskMark = 0 } }).Validated());
        Assert.Throws<InvalidOperationException>(() => (shipped with { Storage = shipped.Storage with { ReferenceDiskMark = shipped.Storage.HddDiskMark } }).Validated());
        Assert.Throws<InvalidOperationException>(() => (shipped with { Storage = shipped.Storage with { EnoughDiskMark = 90001 } }).Validated());
        Assert.Throws<InvalidOperationException>(() => (shipped with { Storage = shipped.Storage with { EnoughGb = 250 } }).Validated());
        Assert.Throws<InvalidOperationException>(() => (shipped with { Storage = shipped.Storage with { EnoughGb = 32001 } }).Validated());
        Assert.Throws<InvalidOperationException>(() => (shipped with { Storage = shipped.Storage with { EnoughDiskMark = 0 } }).Validated());
        Assert.Throws<InvalidOperationException>(() => (shipped with { Ram = shipped.Ram with { ReferenceMhz = -1 } }).Validated());
        Assert.Throws<InvalidOperationException>(() => (shipped with { Ram = shipped.Ram with { EnoughGb = new() { [Purpose.Gaming] = 32 } } }).Validated());
    }

    [Theory]
    [InlineData(Purpose.Gaming)]
    [InlineData(Purpose.Work)]
    [InlineData(Purpose.Office)]
    public void ScoringSettings_Validated_ThrowsWhenEnoughRamIsOutsideTheCapScale(Purpose purpose)
    {
        var ram = TestConfig.Scoring.Ram;
        var fullGb = ram.CapBaseGb * Math.Pow(2, ram.CapLogSpan);
        ScoringSettings With(double gb) =>
            TestConfig.Scoring with { Ram = ram with { EnoughGb = new Dictionary<Purpose, double>(ram.EnoughGb) { [purpose] = gb } } };

        With(fullGb).Validated();
        foreach (var gb in new[] { ram.CapBaseGb, ram.CapBaseGb / 2, fullGb + 1 })
        {
            var broken = With(gb);

            var error = Assert.Throws<InvalidOperationException>(() => broken.Validated());

            Assert.Contains($"Ram:EnoughGb:{purpose} above Ram:CapBaseGb", error.Message);
        }
    }

    [Fact]
    public void ShippedScoringSettings_BindWithDictionaries_AndPassValidation()
    {
        var shipped = TestConfig.Scoring;

        Assert.Same(shipped, shipped.Validated());
        Assert.Equal(0.7, shipped.Storage.SpeedShare[Purpose.Gaming]);
        Assert.Equal(1000, shipped.Storage.HddDiskMark);
        Assert.Equal(90000, shipped.Storage.ReferenceDiskMark);
    }

    [Fact]
    public void Cpu_GamingAndOffice_ScaleSingleThreadByCoresUpToTheFullCreditCount()
    {
        var scorer = Scorer(new() { [BenchmarkMetric.CpuMultiThread] = 0.25, [BenchmarkMetric.CpuSingleThread] = 0.6 });
        Component Cpu(string? cores) => cores == null ? Part(Category.Cpu) : ComponentBuilder.New(Category.Cpu, "x").Spec("Cores", cores);
        foreach (var purpose in new[] { Purpose.Gaming, Purpose.Office })
        {
            Assert.Equal(0.6 * 4 / 6, scorer.CalculateScore(Cpu("4"), purpose), precision: 6);
            Assert.Equal(0.6, scorer.CalculateScore(Cpu("8"), purpose), precision: 6);
            Assert.Equal(0.6, scorer.CalculateScore(Cpu(null), purpose), precision: 6);
        }
        Assert.Equal(0.25, scorer.CalculateScore(Cpu("4"), Purpose.Work), precision: 6);
    }

    [Fact]
    public void Psu_HasNoScorer_AndScoresZero()
    {
        var scorer = Scorer(new() { [BenchmarkMetric.Gpu] = 1 });
        foreach (var purpose in Enum.GetValues<Purpose>())
            Assert.Equal(0, scorer.CalculateScore(ComponentBuilder.New(Category.Psu, "x3d glass 4090").Spec("Wattage", "1000").Spec("Capacity", "2 TB"), purpose));
    }

    [Fact]
    public void UndefinedPurpose_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Scorer().CalculateScore(Part(Category.Cpu), (Purpose)42));

    [Theory]
    [InlineData(Category.Cpu, ScoreSource.Benchmark)]
    [InlineData(Category.Gpu, ScoreSource.Benchmark)]
    [InlineData(Category.Ram, ScoreSource.Heuristic)]
    [InlineData(Category.Ssd, ScoreSource.Heuristic)]
    [InlineData(Category.Hdd, ScoreSource.Heuristic)]
    [InlineData(Category.Cooler, ScoreSource.Heuristic)]
    [InlineData(Category.Motherboard, ScoreSource.Heuristic)]
    [InlineData(Category.Case, ScoreSource.Heuristic)]
    [InlineData(Category.Psu, ScoreSource.None)]
    public void SourceOf_IsBenchmark_OnlyForAPassMarkScore(Category category, ScoreSource expected)
    {
        var scorer = Scorer(new() { [BenchmarkMetric.CpuMultiThread] = 0.5, [BenchmarkMetric.CpuSingleThread] = 0.5, [BenchmarkMetric.Gpu] = 0.5 });
        var part = category == Category.Ram ? Kit("32", "6000") : Part(category);
        Assert.Equal(expected, scorer.SourceOf(part));
    }

    // PassMark knows a CPU only with both marks, so one mark is no match.
    [Fact]
    public void SourceOf_ACpuWithOnlyOneMark_IsNone() =>
        Assert.Equal(ScoreSource.None, Scorer(new() { [BenchmarkMetric.CpuMultiThread] = 0.5 }).SourceOf(Part(Category.Cpu)));

    [Fact]
    public void SourceOf_WithoutPassMarkMatch_IsNone() =>
        Assert.Equal(ScoreSource.None, Scorer().SourceOf(Part(Category.Cpu)));
}
