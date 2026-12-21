using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class BuildObjectiveTests
{
    private static readonly Dictionary<Category, double> EqualWeights = new()
    {
        { Category.Cpu, 0.5 }, { Category.Gpu, 0.5 }
    };

    private static BuildContext Build(double cpuScore, double gpuScore, out FixedScorer scorer)
    {
        scorer = new FixedScorer(new() { ["CPU"] = cpuScore, ["GPU"] = gpuScore });
        return new BuildContext
        {
            Cpu = ComponentBuilder.New(Category.Cpu, "CPU").Build(),
            Gpu = ComponentBuilder.New(Category.Gpu, "GPU").Build()
        };
    }

    [Fact]
    public void BalancedBuild_WithinThreshold_HasNoBottleneckPenalty()
    {
        var build = Build(0.80, 0.80, out var scorer);
        var objective = new BuildObjective(scorer, TestConfig.Objective);

        // Σ(0.5·0.8 + 0.5·0.8) = 0.80, gap 0 ≤ 0.15 ⇒ no penalty
        Assert.Equal(0.80, objective.Evaluate(build, EqualWeights, Purpose.Gaming), precision: 6);
    }

    [Fact]
    public void ImbalancedBuild_BeyondThreshold_IsPenalized()
    {
        var build = Build(0.64, 0.25, out var scorer);
        var objective = new BuildObjective(scorer, TestConfig.Objective); // λ=0.5, threshold=0.15

        // weighted (linear) = 0.5·0.64 + 0.5·0.25 = 0.445; gap on the shown scale √0.64 − √0.25 = 0.30
        // ⇒ penalty 0.5·(0.30−0.15) = 0.075
        Assert.Equal(0.370, objective.Evaluate(build, EqualWeights, Purpose.Gaming), precision: 6);
    }

    [Fact]
    public void OfficeAndWork_PayNoBottleneckPenalty_WithTheShippedSettings()
    {
        var build = Build(0.64, 0.25, out var scorer);
        var objective = new BuildObjective(scorer, TestConfig.Objective);

        Assert.Equal(0.445, objective.Evaluate(build, EqualWeights, Purpose.Office), precision: 6);
        Assert.Equal(0.445, objective.Evaluate(build, EqualWeights, Purpose.Work), precision: 6);
    }

    [Fact]
    public void MissingCpuOrGpu_AppliesNoBottleneckPenalty()
    {
        var scorer = new FixedScorer(new() { ["CPU"] = 0.9 });
        var build = new BuildContext { Cpu = ComponentBuilder.New(Category.Cpu, "CPU").Build() };
        var objective = new BuildObjective(scorer, TestConfig.Objective);

        // Only CPU present: 0.5·0.9 = 0.45, no penalty (GPU missing)
        Assert.Equal(0.45, objective.Evaluate(build, EqualWeights, Purpose.Gaming), precision: 6);
    }

    [Fact]
    public void Gaming_FourCoreHighSingleThreadCpuWithTopGpu_PaysABottleneckPenalty()
    {
        var scorer = new PerformanceScorer(new TestBenchmarks(), TestConfig.Scoring);
        var build = new BuildContext
        {
            Cpu = ComponentBuilder.New(Category.Cpu, "CPU").Spec("BoostClock", "5.4").Spec("Cores", "4").Build(),
            Gpu = ComponentBuilder.New(Category.Gpu, "GPU").Spec("VRAM", "24").Build()
        };
        var objective = new BuildObjective(scorer, TestConfig.Objective);

        double weighted = EqualWeights.Sum(w => w.Value * scorer.CalculateScore(build[w.Key]!, Purpose.Gaming));

        // CPU 0.9 × 4/6 = 0.6 vs GPU 1.0: shown gap 1 − √0.6 ≈ 0.225 > 0.15
        Assert.True(objective.Evaluate(build, EqualWeights, Purpose.Gaming) < weighted - 1e-6);
    }
}
