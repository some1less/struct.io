using Struct.DAL.Models;

namespace Struct.BLL.Core.Scoring;

public interface IPerformanceScorer
{
    double CalculateScore(Component component, Purpose purpose = Purpose.Gaming);

    /// <summary>Whether <see cref="CalculateScore"/> reads a PassMark ratio for this part or falls back to the heuristic.</summary>
    ScoreSource SourceOf(Component component, Purpose purpose = Purpose.Gaming);
}