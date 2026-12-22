using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation;

/// <summary>
/// Scalar quality of a whole build: Σ(weightᵢ × scoreᵢ) over linear scores, minus a CPU↔GPU imbalance penalty.
/// Maximized by the local-search upgrade pass (and, later, the exact solver).
/// </summary>
public class BuildObjective
{
    private readonly IPerformanceScorer _scorer;
    private readonly ObjectiveSettings _settings;

    public BuildObjective(IPerformanceScorer scorer, ObjectiveSettings settings)
    {
        _scorer = scorer;
        _settings = settings;
    }

    public double Evaluate(BuildContext build, IReadOnlyDictionary<Category, double> weights, Purpose purpose)
    {
        double sum = 0;
        foreach (var (category, weight) in weights)
        {
            var component = build[category];
            if (component != null)
                sum += weight * _scorer.CalculateScore(component, purpose);
        }
        // The shipped settings list only Gaming: Work and Office need no GPU in the CPU's class.
        if (_settings.BottleneckPurposes is { } only && !only.Contains(purpose)) return sum;
        return sum - _settings.BottleneckWeight * BottleneckPenalty(build, purpose);
    }

    private double BottleneckPenalty(BuildContext build, Purpose purpose)
    {
        if (build.Cpu == null || build.Gpu == null) return 0;
        // A part PassMark does not know can only be pinned: the balance cannot be judged.
        if (_scorer.SourceOf(build.Cpu, purpose) == ScoreSource.None || _scorer.SourceOf(build.Gpu, purpose) == ScoreSource.None) return 0;
        // On the displayed (√) scale, the one the UI meter and θ are expressed in.
        double cpu = PerformanceScorer.Display(_scorer.CalculateScore(build.Cpu, purpose));
        double gpu = PerformanceScorer.Display(_scorer.CalculateScore(build.Gpu, purpose));
        double gap = Math.Abs(cpu - gpu);
        return Math.Max(0, gap - _settings.BottleneckThreshold);
    }
}
