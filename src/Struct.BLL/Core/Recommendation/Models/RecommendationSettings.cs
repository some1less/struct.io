using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation.Models;

public record RecommendationSettings
{
    public decimal MinBudget { get; init; }

    /// <summary>A pick may exceed its slot budget by this factor (still capped by the remaining total).</summary>
    public decimal SlotBudgetTolerance { get; init; }

    public Dictionary<Purpose, PurposeProfile> Profiles { get; init; } = new();
}

/// <summary>Sequence order is deliberate: CPU/GPU before PSU (TDP known), GPU before Case (length known).</summary>
public record PurposeProfile
{
    public List<Category> Sequence { get; init; } = new();
    public Dictionary<Category, double> Weights { get; init; } = new();
    public PartFloorSettings Floors { get; init; } = new();
}

/// <summary>Minimums for slots the scorer does not rank. 0 or empty means no floor.</summary>
public record PartFloorSettings
{
    public double MinSsdCapacityGb { get; init; }
    public double MinRamCapacityGb { get; init; }
    public double MinRamModules { get; init; }

    /// <summary>An 80 PLUS tier name, e.g. "Bronze".</summary>
    public string MinPsuEfficiency { get; init; } = "";
}
