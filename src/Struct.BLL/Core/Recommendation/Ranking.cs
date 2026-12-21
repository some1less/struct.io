using Struct.BLL.Core.Scoring;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation;

/// <summary>Best score first, then the cheaper part, then the lower Id: one order, so greedy and exact agree on ties.</summary>
internal static class Ranking
{
    public static IEnumerable<(Component Part, double Score)> RankByScore(this IEnumerable<(Component Part, double Score)> scored) =>
        scored.OrderByDescending(p => p.Score).ThenBy(p => p.Part.Price).ThenBy(p => p.Part.Id);

    public static IEnumerable<Component> RankByScore(this IEnumerable<Component> parts, IPerformanceScorer scorer, Purpose purpose) =>
        parts.Select(c => (Part: c, Score: scorer.CalculateScore(c, purpose))).RankByScore().Select(p => p.Part);
}
