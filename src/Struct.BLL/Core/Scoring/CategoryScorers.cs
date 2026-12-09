using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Scoring;

/// <summary>
/// Source: PassMark and the Cores spec. Work uses the CPU Mark (all cores). Gaming and Office use the single-thread
/// rating × min(1, Cores / GamingFullCreditCores); a missing Cores spec leaves the rating as is.
/// </summary>
public sealed class CpuScorer(IBenchmarkProvider benchmarks, ScoringSettings settings) : ICategoryScorer
{
    public Category Category => Category.Cpu;

    public double Score(Component component, Purpose purpose)
    {
        if (purpose == Purpose.Work) return benchmarks.Ratio(component, BenchmarkMetric.CpuMultiThread) ?? 0;
        // shortcut: Office reuses the Gaming rules until issue #34 removes it
        double cores = SpecReader.GetNumber(component.TechnicalSpecs, Spec.Cores, 0);
        double factor = cores <= 0 ? 1 : Math.Min(1, cores / settings.GamingFullCreditCores);
        return (benchmarks.Ratio(component, BenchmarkMetric.CpuSingleThread) ?? 0) * factor;
    }
}

/// <summary>Source: PassMark G3D Mark. Only Gaming and Office score a GPU.</summary>
public sealed class GpuScorer(IBenchmarkProvider benchmarks) : ICategoryScorer
{
    public Category Category => Category.Gpu;

    public double Score(Component component, Purpose purpose) =>
        purpose == Purpose.Work ? 0 : benchmarks.Ratio(component, BenchmarkMetric.Gpu) ?? 0;
}

/// <summary>Source: the Capacity and Speed specs. Work only: 0.8 × capacity + 0.2 × speed, each against a fixed 128 GB DDR5-6400 reference kit.</summary>
public sealed class RamScorer : ICategoryScorer
{
    private const double ReferenceGb = 128, ReferenceMhz = 6400;

    public Category Category => Category.Ram;

    public double Score(Component component, Purpose purpose)
    {
        if (purpose != Purpose.Work) return 0;
        double gb = SpecReader.GetNumber(component.TechnicalSpecs, Spec.Capacity, 0);
        double mhz = SpecReader.GetNumber(component.TechnicalSpecs, Spec.Speed, 0);
        return 0.8 * Math.Min(gb / ReferenceGb, 1) + 0.2 * Math.Min(mhz / ReferenceMhz, 1);
    }
}
