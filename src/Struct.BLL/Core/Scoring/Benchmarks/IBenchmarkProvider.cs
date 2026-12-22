using Struct.DAL.Models;

namespace Struct.BLL.Core.Scoring.Benchmarks;

public enum BenchmarkMetric { CpuMultiThread, CpuSingleThread, Gpu }

public interface IBenchmarkProvider
{
    /// <summary>0..1 PassMark ratio for the part, or null when PassMark has no match.</summary>
    double? Ratio(Component component, BenchmarkMetric metric);
}

public static class BenchmarkMatching
{
    /// <summary>False for a CPU or GPU PassMark does not know; other categories need no match.</summary>
    public static bool Matches(this IBenchmarkProvider benchmarks, Component component) => component.Category switch
    {
        Category.Cpu => benchmarks.Ratio(component, BenchmarkMetric.CpuMultiThread) != null
                        && benchmarks.Ratio(component, BenchmarkMetric.CpuSingleThread) != null,
        Category.Gpu => benchmarks.Ratio(component, BenchmarkMetric.Gpu) != null,
        _ => true
    };
}
