using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Scoring;

/// <summary>Hands each component to the scorer of its category. A category without a scorer scores 0.</summary>
public class PerformanceScorer : IPerformanceScorer
{
    private readonly Dictionary<Category, ICategoryScorer> _scorers;

    public PerformanceScorer(IBenchmarkProvider benchmarks)
    {
        ICategoryScorer[] scorers = [new CpuScorer(benchmarks), new GpuScorer(benchmarks), new RamScorer()];
        _scorers = scorers.ToDictionary(s => s.Category);
    }

    public double CalculateScore(Component component, Purpose purpose = Purpose.Gaming)
    {
        // shortcut: Office reuses the Gaming rules until issue #34 removes it
        if (!Enum.IsDefined(purpose)) throw new ArgumentOutOfRangeException(nameof(purpose), purpose, null);
        if (component.TechnicalSpecs == null) return 0.0;
        return _scorers.TryGetValue(component.Category, out var scorer) ? scorer.Score(component, purpose) : 0.0;
    }

    // CPU and GPU scores are PassMark ratios; 0 means no match, or the purpose does not score the part.
    public ScoreSource SourceOf(Component component, Purpose purpose = Purpose.Gaming) =>
        component.Category is Category.Cpu or Category.Gpu && CalculateScore(component, purpose) > 0
            ? ScoreSource.Benchmark : ScoreSource.Heuristic;

    /// <summary>
    /// The score as shown to people: √ lifts mid-tier parts (0.25 shows as 0.50). It is only for display and for the
    /// CPU↔GPU balance check, which compares the tiers people see; the objective sums the linear score.
    /// </summary>
    public static double Display(double score) => Math.Sqrt(score);
}
