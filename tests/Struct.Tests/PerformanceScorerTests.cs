using Struct.BLL.Core;
using Struct.BLL.Core.Scoring;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class PerformanceScorerTests
{
    private sealed class FakeBenchmarks(Dictionary<BenchmarkMetric, double> ratios) : IBenchmarkProvider
    {
        public double? Ratio(Component component, BenchmarkMetric metric) =>
            ratios.TryGetValue(metric, out var r) ? r : null;

        public IEnumerable<string> Unmatched(IEnumerable<Component> components) => [];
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
    [InlineData(Purpose.Work, 0.0)]
    public void Gpu_ScoresOnlyForGamingAndOffice(Purpose purpose, double expected) =>
        Assert.Equal(expected, Scorer(new() { [BenchmarkMetric.Gpu] = 0.7 }).CalculateScore(Part(Category.Gpu), purpose), precision: 6);

    private static Component Kit(string capacity, string speed) =>
        ComponentBuilder.New(Category.Ram, "kit").Spec("Capacity", capacity).Spec("Speed", speed);

    [Fact]
    public void Ram_Work_CapacityDominatesSpeed_AgainstTheFixedReferenceKit()
    {
        var scorer = Scorer();
        Assert.Equal(1.0, scorer.CalculateScore(Kit("128", "6400"), Purpose.Work), precision: 6);
        Assert.Equal(1.0, scorer.CalculateScore(Kit("256", "8000"), Purpose.Work), precision: 6);
        Assert.Equal(0.6, scorer.CalculateScore(Kit("64", "6400"), Purpose.Work), precision: 6);
        Assert.True(scorer.CalculateScore(Kit("64", "3200"), Purpose.Work) > scorer.CalculateScore(Kit("32", "6400"), Purpose.Work));
        Assert.Equal(scorer.CalculateScore(Kit("32", "6000"), Purpose.Work), scorer.CalculateScore(Kit("32", "DDR5-6000"), Purpose.Work), precision: 6);
    }

    [Theory]
    [InlineData(Purpose.Gaming)]
    [InlineData(Purpose.Office)]
    public void Ram_OutsideWork_ScoresZero(Purpose purpose) =>
        Assert.Equal(0, Scorer().CalculateScore(Kit("128", "6400"), purpose));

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
    public void ScoringSettings_Validated_ThrowsOnAZeroValue()
    {
        Assert.Throws<InvalidOperationException>(() => (TestConfig.Scoring with { GamingFullCreditCores = 0 }).Validated());
        Assert.Equal(TestConfig.Scoring, TestConfig.Scoring.Validated());
    }

    [Theory]
    [InlineData(Category.Motherboard)]
    [InlineData(Category.Psu)]
    [InlineData(Category.Case)]
    [InlineData(Category.Cooler)]
    [InlineData(Category.Ssd)]
    [InlineData(Category.Hdd)]
    public void UnscoredCategories_ScoreZero(Category category)
    {
        var scorer = Scorer(new() { [BenchmarkMetric.Gpu] = 1 });
        foreach (var purpose in Enum.GetValues<Purpose>())
            Assert.Equal(0, scorer.CalculateScore(ComponentBuilder.New(category, "x3d glass 4090").Spec("Capacity", "2 TB").Spec("Wattage", "1000"), purpose));
    }

    [Fact]
    public void UndefinedPurpose_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Scorer().CalculateScore(Part(Category.Cpu), (Purpose)42));

    [Theory]
    [InlineData(Category.Cpu, Purpose.Gaming, ScoreSource.Benchmark)]
    [InlineData(Category.Cpu, Purpose.Work, ScoreSource.Benchmark)]
    [InlineData(Category.Gpu, Purpose.Gaming, ScoreSource.Benchmark)]
    [InlineData(Category.Gpu, Purpose.Work, ScoreSource.Heuristic)]
    [InlineData(Category.Ram, Purpose.Work, ScoreSource.Heuristic)]
    public void SourceOf_IsBenchmark_OnlyForAPassMarkScore(Category category, Purpose purpose, ScoreSource expected)
    {
        var scorer = Scorer(new() { [BenchmarkMetric.CpuMultiThread] = 0.5, [BenchmarkMetric.CpuSingleThread] = 0.5, [BenchmarkMetric.Gpu] = 0.5 });
        var part = category == Category.Ram ? Kit("32", "6000") : Part(category);
        Assert.Equal(expected, scorer.SourceOf(part, purpose));
    }

    [Fact]
    public void SourceOf_WithoutPassMarkMatch_IsHeuristic() =>
        Assert.Equal(ScoreSource.Heuristic, Scorer().SourceOf(Part(Category.Cpu)));
}
