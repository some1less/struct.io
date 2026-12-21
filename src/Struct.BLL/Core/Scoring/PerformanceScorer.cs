using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Scoring;

/// <summary>Hands each component to the scorer of its category. Only the PSU has no scorer and scores 0.</summary>
public class PerformanceScorer : IPerformanceScorer
{
    private readonly Dictionary<Category, ICategoryScorer> _scorers;

    public PerformanceScorer(IBenchmarkProvider benchmarks, ScoringSettings settings)
    {
        ICategoryScorer[] scorers =
        [
            new CpuScorer(benchmarks, settings), new GpuScorer(benchmarks), new RamScorer(settings),
            new StorageScorer(Category.Ssd, settings), new StorageScorer(Category.Hdd, settings), new CoolerScorer(settings),
            new MotherboardScorer(settings), new CaseScorer(settings)
        ];
        _scorers = scorers.ToDictionary(s => s.Category);
    }

    public double CalculateScore(Component component, Purpose purpose = Purpose.Gaming)
    {
        if (!Enum.IsDefined(purpose)) throw new ArgumentOutOfRangeException(nameof(purpose), purpose, null);
        if (component.TechnicalSpecs == null) return 0.0;
        return _scorers.TryGetValue(component.Category, out var scorer) ? scorer.Score(component, purpose) : 0.0;
    }

    // CPU and GPU scores are PassMark ratios (0 means no match, and no score); other scored categories come from specs.
    public ScoreSource SourceOf(Component component, Purpose purpose = Purpose.Gaming) =>
        component.Category is Category.Cpu or Category.Gpu
            ? CalculateScore(component, purpose) > 0 ? ScoreSource.Benchmark : ScoreSource.None
            : _scorers.ContainsKey(component.Category) ? ScoreSource.Heuristic : ScoreSource.None;

    /// <summary>
    /// The score as shown to people: √ lifts mid-tier parts (0.25 shows as 0.50). It is only for display and for the
    /// CPU↔GPU balance check, which compares the tiers people see; the objective sums the linear score.
    /// </summary>
    public static double Display(double score) => Math.Sqrt(score);
}
