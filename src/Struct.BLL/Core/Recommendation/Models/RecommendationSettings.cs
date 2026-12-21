using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation.Models;

public record RecommendationSettings
{
    public decimal MinBudget { get; init; }

    /// <summary>A pick may exceed its slot budget by this factor (still capped by the remaining total).</summary>
    public decimal SlotBudgetTolerance { get; init; }

    public Dictionary<Purpose, PurposeProfile> Profiles { get; init; } = new();

    /// <summary>Fails at startup on an unknown PSU tier.</summary>
    public RecommendationSettings Validated()
    {
        foreach (var (purpose, profile) in Profiles)
        {
            // An unknown tier would rank like "no floor".
            if (profile.Floors.MinPsuEfficiency is { Length: > 0 } tier && PartFloors.EfficiencyRank(tier) < 0)
                throw new InvalidOperationException(
                    $"Engine:Recommendation:Profiles:{purpose}:Floors:MinPsuEfficiency is not an 80 PLUS tier: {tier}.");
        }
        return this;
    }
}

/// <summary>Sequence order is deliberate: CPU/GPU before PSU (TDP known), GPU before Case (length known).</summary>
public record PurposeProfile
{
    public List<Category> Sequence { get; init; } = new();
    public Dictionary<Category, double> Weights { get; init; } = new();
    public PartFloorSettings Floors { get; init; } = new();

    /// <summary>When a slot here is not pinned, multi-start repeats its starts with these slots uncapped.</summary>
    public List<Category> AltStartUncappedSlots { get; init; } = new();
}

/// <summary>A part below its minimum is never a candidate, whatever its score. 0 or empty means no floor.</summary>
public record PartFloorSettings
{
    /// <summary>960 GB counts as the 1 TB class.</summary>
    public double MinSsdCapacityGb { get; init; }
    public double MinRamCapacityGb { get; init; }
    public double MinRamModules { get; init; }

    /// <summary>An 80 PLUS tier name, e.g. "Bronze".</summary>
    public string MinPsuEfficiency { get; init; } = "";
}
