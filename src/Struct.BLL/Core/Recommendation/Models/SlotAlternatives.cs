using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Scoring;

namespace Struct.BLL.Core.Recommendation.Models;

/// <param name="NearestIds">Up to two cheaper, then up to two dearer steps that are worth their price, cheapest first.</param>
/// <param name="Parts">Every priced part of the slot, the current one included, cheapest first.</param>
public record SlotAlternatives(string Category, IReadOnlyList<int> NearestIds, IReadOnlyList<PartAlternative> Parts);

/// <summary>A <see cref="Violation"/> with its slots by name.</summary>
public record PartConflict(ViolationCode Code, IReadOnlyList<string> Slots, double? Needs, double? Has);

/// <summary>One part against the other parts of the build; the total is the build's with this part in the slot.</summary>
/// <param name="Conflicts">One per violation, in the same order.</param>
/// <param name="RequiredWatts">What the build with this part needs, rounded up; null when that build has no PSU.</param>
public record PartAlternative(int ComponentId, bool IsCompatible, IReadOnlyList<string> Violations,
    IReadOnlyList<PartConflict> Conflicts, double? RequiredWatts, double PerformanceScore, ScoreSource ScoreSource, decimal NewTotalPrice);
