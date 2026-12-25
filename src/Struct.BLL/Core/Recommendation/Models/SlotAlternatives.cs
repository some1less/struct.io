using Struct.BLL.Core.Scoring;

namespace Struct.BLL.Core.Recommendation.Models;

/// <param name="NearestIds">Up to two cheaper, then up to two dearer steps, cheapest first.</param>
/// <param name="Parts">Every priced part of the slot, the current one included, cheapest first.</param>
public record SlotAlternatives(string Category, IReadOnlyList<int> NearestIds, IReadOnlyList<PartAlternative> Parts);

/// <summary>One part against the other parts of the build; the total is the build's with this part in the slot.</summary>
public record PartAlternative(int ComponentId, bool IsCompatible, IReadOnlyList<string> Violations, double PerformanceScore,
    ScoreSource ScoreSource, decimal NewTotalPrice);
