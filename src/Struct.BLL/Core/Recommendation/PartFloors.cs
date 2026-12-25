using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Recommendation.Tasks;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation;

/// <summary>Recommendation policy, not compatibility: a floor guarantees a minimum that a score only trades against price. Every slot but the PSU is scored.</summary>
public static class PartFloors
{
    private static readonly string[] EfficiencyTiers = Enum.GetNames<PsuEfficiency>();

    /// <summary>Whether the recommender may pick the part: PassMark knows it and it passes the floors.</summary>
    public static bool IsCandidate(Component part, PartFloorSettings floors, IBenchmarkProvider benchmarks) =>
        benchmarks.Matches(part) && Passes(part, floors);

    // A missing or unparseable spec fails: a floor guarantees a minimum, unlike compatibility's silent pass.
    public static bool Passes(Component part, PartFloorSettings floors) => part.Category switch
    {
        Category.Cpu => Number(part, Spec.Cores) >= floors.MinCpuCores && (!floors.RequireCpuGraphics || CpuGraphics.Has(part)),
        Category.Gpu => Number(part, Spec.Vram) >= floors.MinGpuVramGb,
        Category.Ssd => Number(part, Spec.Capacity) >= floors.MinSsdCapacityGb,
        Category.Ram => Number(part, Spec.Capacity) >= floors.MinRamCapacityGb && Number(part, Spec.Modules) >= floors.MinRamModules,
        Category.Psu => floors.MinPsuEfficiency is not { } min || EfficiencyRank(SpecReader.GetString(part.TechnicalSpecs, Spec.Efficiency)) >= (int)min,
        _ => true
    };

    private static double Number(Component part, string key) => SpecReader.GetNumber(part.TechnicalSpecs, key, 0);

    private static int EfficiencyRank(string? value) =>
        string.IsNullOrEmpty(value) ? -1 : Array.FindIndex(EfficiencyTiers, t => value.Contains(t, StringComparison.OrdinalIgnoreCase));
}
