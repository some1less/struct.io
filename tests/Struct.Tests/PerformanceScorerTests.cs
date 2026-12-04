using Struct.BLL.Core;
using Struct.BLL.Core.Scoring;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

/// <summary>
/// Characterization tests for the PerformanceScorer (Feedback - Performance Scorer). Pins both
/// the behavior that is correct (purpose-awareness, normalized range) and the known distortions
/// (untiered GPUs collapsing to 0) so fixes are intentional and visible.
/// </summary>
public class PerformanceScorerTests
{
    private readonly PerformanceScorer _scorer = new();

    private static Component X3dCpu() => ComponentBuilder.New(Category.Cpu, "AMD Ryzen 7 7800X3D")
        .Spec("Socket", "AM5").Spec("Cores", "8").Spec("Threads", "16")
        .Spec("BaseClock", "4.2").Spec("BoostClock", "5.0");

    private static Component I9Cpu() => ComponentBuilder.New(Category.Cpu, "Intel Core i9-14900K")
        .Spec("Socket", "LGA1700").Spec("Cores", "24").Spec("Threads", "32")
        .Spec("BaseClock", "3.2").Spec("BoostClock", "6.0");

    // ---- Purpose-awareness (correct behavior worth defending) ----------

    [Fact]
    public void Gaming_PrefersX3D_Over_24CoreI9()
    {
        Assert.True(_scorer.CalculateScore(X3dCpu(), Purpose.Gaming) > _scorer.CalculateScore(I9Cpu(), Purpose.Gaming));
    }

    [Fact]
    public void Work_Prefers24CoreI9_Over_X3D()
    {
        Assert.True(_scorer.CalculateScore(I9Cpu(), Purpose.Work) > _scorer.CalculateScore(X3dCpu(), Purpose.Work));
    }

    [Fact]
    public void Office_ScoresLikeGaming_KnownGap()
    {
        // Office has no scoring rules of its own yet (plan step 4.3).
        foreach (var c in new[] { X3dCpu(), I9Cpu() })
            Assert.Equal(_scorer.CalculateScore(c, Purpose.Gaming), _scorer.CalculateScore(c, Purpose.Office), precision: 6);
    }

    [Fact]
    public void UndefinedPurpose_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => _scorer.CalculateScore(X3dCpu(), (Purpose)42));

    // ---- Normalized output range ---------------------------------------

    [Theory]
    [InlineData(Purpose.Gaming)]
    [InlineData(Purpose.Work)]
    public void Score_StaysWithinUnitInterval(Purpose purpose)
    {
        foreach (var c in new[] { X3dCpu(), I9Cpu() })
        {
            double score = _scorer.CalculateScore(c, purpose);
            Assert.InRange(score, 0.0, 1.0);
        }
    }

    // ---- Storage parsing (correct: TB normalization) -------------------

    [Fact]
    public void Storage_OneTb_ScoresSameAs_ThousandGb()
    {
        Component tb = ComponentBuilder.New(Category.Ssd, "NVMe 1TB").Spec("Capacity", "1 TB").Spec("Interface", "NVMe");
        Component gb = ComponentBuilder.New(Category.Ssd, "NVMe 1000GB").Spec("Capacity", "1000 GB").Spec("Interface", "NVMe");

        Assert.Equal(_scorer.CalculateScore(gb), _scorer.CalculateScore(tb), precision: 6);
    }

    // ---- KNOWN DISTORTIONS (pin current behavior) ----------------------

    [Fact]
    public void Ram_DirtySpeedString_ScoresLikeCleanValue()
    {
        Component dirty = ComponentBuilder.New(Category.Ram, "Kit A")
            .Spec("Type", "DDR5").Spec("Capacity", "32").Spec("Modules", "2").Spec("Speed", "DDR5-6000");
        Component clean = ComponentBuilder.New(Category.Ram, "Kit B")
            .Spec("Type", "DDR5").Spec("Capacity", "32").Spec("Modules", "2").Spec("Speed", "6000");

        Assert.Equal(_scorer.CalculateScore(clean), _scorer.CalculateScore(dirty), precision: 6);
        Assert.True(_scorer.CalculateScore(dirty) < 1.0);
    }

    [Fact]
    public void Gpu_NotInTierList_CollapsesToZero_KnownGap()
    {
        // Feedback: a GT 1030 (and any untiered/future GPU) scores exactly 0.000.
        Component gt1030 = ComponentBuilder.New(Category.Gpu, "GeForce GT 1030")
            .Spec("VRAM", "2").Spec("CoreClock", "1227");

        Assert.Equal(0.0, _scorer.CalculateScore(gt1030, Purpose.Gaming), precision: 6);
    }

    // ---- Benchmark-backed scoring ----

    private sealed class FakeBenchmarks(Dictionary<BenchmarkMetric, double> ratios) : IBenchmarkProvider
    {
        public double? Ratio(Component component, BenchmarkMetric metric) =>
            ratios.TryGetValue(metric, out var r) ? r : null;

        public IEnumerable<string> Unmatched(IEnumerable<Component> components) => [];
    }

    [Fact]
    public void Cpu_WithBenchmarks_Work_UsesMultiThread_GamingAndOffice_UseSingleThread()
    {
        // Both are 0..1 ratios, scored as they are; √ is applied only for display.
        var scorer = new PerformanceScorer(new FakeBenchmarks(new()
            { [BenchmarkMetric.CpuMultiThread] = 0.25, [BenchmarkMetric.CpuSingleThread] = 0.81 }));
        Component c = ComponentBuilder.New(Category.Cpu, "anything");
        Assert.Equal(0.25, scorer.CalculateScore(c, Purpose.Work), precision: 6);
        Assert.Equal(0.81, scorer.CalculateScore(c, Purpose.Gaming), precision: 6);
        Assert.Equal(0.81, scorer.CalculateScore(c, Purpose.Office), precision: 6);
        Assert.Equal(0.9, PerformanceScorer.Display(0.81), precision: 6);
    }

    [Fact]
    public void Cpu_Gaming_WithoutSingleThreadRatio_IgnoresMultiThread_FallsBackToHeuristic()
    {
        var scorer = new PerformanceScorer(new FakeBenchmarks(new() { [BenchmarkMetric.CpuMultiThread] = 0.01 }));
        Assert.Equal(_scorer.CalculateScore(X3dCpu(), Purpose.Gaming), scorer.CalculateScore(X3dCpu(), Purpose.Gaming), precision: 6);
    }

    [Fact]
    public void Gpu_WithBenchmarkRatio_UsesIt_OverHeuristic()
    {
        var scorer = new PerformanceScorer(new FakeBenchmarks(new() { [BenchmarkMetric.Gpu] = 1 }));
        Component c = ComponentBuilder.New(Category.Gpu, "anything");
        Assert.Equal(1.0, scorer.CalculateScore(c, Purpose.Gaming), precision: 6);
    }

    [Fact]
    public void Cpu_WithoutBenchmarks_FallsBackToHeuristic()
    {
        Assert.True(_scorer.CalculateScore(X3dCpu(), Purpose.Gaming) > 0);
    }

    // ---- SourceOf ----

    [Fact]
    public void SourceOf_Cpu_FollowsThePurposesSpec()
    {
        Component c = ComponentBuilder.New(Category.Cpu, "anything").Spec("SingleThreadScore", "0.8");

        Assert.Equal(ScoreSource.Benchmark, _scorer.SourceOf(c, Purpose.Gaming));
        Assert.Equal(ScoreSource.Benchmark, _scorer.SourceOf(c, Purpose.Office));
        Assert.Equal(ScoreSource.Heuristic, _scorer.SourceOf(c, Purpose.Work));
    }

    [Fact]
    public void SourceOf_Gpu_WithBenchmarkScore_IsBenchmark()
    {
        Component c = ComponentBuilder.New(Category.Gpu, "anything").Spec("BenchmarkScore", "0.5");

        Assert.Equal(ScoreSource.Benchmark, _scorer.SourceOf(c, Purpose.Gaming));
    }

    [Fact]
    public void SourceOf_MissingOrUnparsableScore_IsHeuristic()
    {
        Component none = ComponentBuilder.New(Category.Gpu, "anything");
        Component junk = ComponentBuilder.New(Category.Gpu, "anything").Spec("BenchmarkScore", "n/a");

        Assert.Equal(ScoreSource.Heuristic, _scorer.SourceOf(none));
        Assert.Equal(ScoreSource.Heuristic, _scorer.SourceOf(junk));
    }

    [Fact]
    public void SourceOf_CategoryWithoutBenchmarkPath_IsHeuristic_EvenWithTheSpec()
    {
        Component ram = ComponentBuilder.New(Category.Ram, "anything").Spec("BenchmarkScore", "0.9");

        Assert.Equal(ScoreSource.Heuristic, _scorer.SourceOf(ram));
    }
}
