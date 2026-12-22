using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation;

/// <summary>Recommendation policy, not compatibility: a floor guarantees a minimum that a score only trades against price. Every slot but the PSU is scored.</summary>
public static class PartFloors
{
    private static readonly string[] EfficiencyTiers = ["Bronze", "Silver", "Gold", "Platinum", "Titanium"];

    /// <summary>Whether the recommender may pick the part: PassMark knows it and it passes the floors.</summary>
    public static bool IsCandidate(Component part, PartFloorSettings floors, IBenchmarkProvider benchmarks) =>
        benchmarks.Matches(part) && Passes(part, floors);

    // A missing or unparseable spec fails: a floor guarantees a minimum, unlike compatibility's silent pass.
    public static bool Passes(Component part, PartFloorSettings floors) => part.Category switch
    {
        Category.Ssd => Number(part, Spec.Capacity) >= floors.MinSsdCapacityGb,
        Category.Ram => Number(part, Spec.Capacity) >= floors.MinRamCapacityGb && Number(part, Spec.Modules) >= floors.MinRamModules,
        Category.Psu => EfficiencyRank(SpecReader.GetString(part.TechnicalSpecs, Spec.Efficiency)) >= EfficiencyRank(floors.MinPsuEfficiency),
        _ => true
    };

    private static double Number(Component part, string key) => SpecReader.GetNumber(part.TechnicalSpecs, key, 0);

    internal static int EfficiencyRank(string? value) =>
        string.IsNullOrEmpty(value) ? -1 : Array.FindIndex(EfficiencyTiers, t => value.Contains(t, StringComparison.OrdinalIgnoreCase));
}
