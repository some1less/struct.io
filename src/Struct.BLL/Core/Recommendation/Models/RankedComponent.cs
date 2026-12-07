using Struct.BLL.Core.Scoring;
using Struct.BLL.DTOs;

namespace Struct.BLL.Core.Recommendation.Models;

public class RankedComponent
{
    public int Rank { get; set; }
    public ComponentDto Component { get; set; } = null!;
    public double PerformanceScore { get; set; }

    /// <summary>Whether the score comes from a PassMark ratio or from the spec heuristic.</summary>
    public ScoreSource ScoreSource { get; set; }
}