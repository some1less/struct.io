using Struct.DAL.Models;

namespace Struct.BLL.Core.Scoring.Benchmarks;

public enum BenchmarkMetric { CpuMultiThread, CpuSingleThread, Gpu }

public interface IBenchmarkProvider
{
    /// <summary>0..1 PassMark ratio for the part, or null when PassMark has no match.</summary>
    double? Ratio(Component component, BenchmarkMetric metric);

    /// <summary>Names of CPUs and GPUs that have no PassMark match.</summary>
    IEnumerable<string> Unmatched(IEnumerable<Component> components);
}
