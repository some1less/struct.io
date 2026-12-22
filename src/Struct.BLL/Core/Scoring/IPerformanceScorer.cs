using Struct.DAL.Models;

namespace Struct.BLL.Core.Scoring;

public interface IPerformanceScorer
{
    double CalculateScore(Component component, Purpose purpose = Purpose.Gaming);

    /// <summary>Where the score comes from: PassMark for a CPU or GPU it knows, the specs for other scored categories,
    /// None for a part with no score (the PSU, or a CPU or GPU PassMark does not know).</summary>
    ScoreSource SourceOf(Component component, Purpose purpose = Purpose.Gaming);
}