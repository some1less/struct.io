using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;

namespace Struct.Tests.TestSupport;

/// <summary>
/// Invented benchmark ratios read from the parts' own specs (CPU: boost clock and cores, GPU: VRAM; 0.5 when absent),
/// so no real PassMark data enters the tests. A part whose name contains "unmatched" has no match.
/// </summary>
public sealed class TestBenchmarks : IBenchmarkProvider
{
    public double? Ratio(Component component, BenchmarkMetric metric)
    {
        if (component.Name.Contains("unmatched", StringComparison.OrdinalIgnoreCase)) return null;
        var specs = component.TechnicalSpecs;
        return metric switch
        {
            BenchmarkMetric.CpuSingleThread => Share(specs, Spec.BoostClock, 6),
            BenchmarkMetric.CpuMultiThread => Share(specs, Spec.Cores, 24),
            _ => Share(specs, Spec.Vram, 24)
        };
    }

    public IEnumerable<string> Unmatched(IEnumerable<Component> components) =>
        components.Where(c => c.Category is Category.Cpu or Category.Gpu && Ratio(c, BenchmarkMetric.Gpu) == null).Select(c => c.Name);

    private static double Share(Dictionary<string, string> specs, string key, double reference) =>
        Math.Min(SpecReader.GetNumber(specs, key, reference / 2) / reference, 1);
}
