namespace Struct.BLL.Core.Recommendation.Models;

public class SlotRecommendation
{
    public string Category { get; set; } = string.Empty;
    public decimal AllocatedBudget { get; set; }

    /// <summary>The chosen part's price as a fraction of the build's total.</summary>
    public decimal PriceShare { get; set; }

    /// <summary>1 + compatible parts with a strictly higher score, ignoring price.</summary>
    public int OverallRank { get; set; }

    /// <summary>Size of the compatible pool, the chosen part included.</summary>
    public int OverallCount { get; set; }

    /// <summary>Price of the highest-scoring compatible part (the cheapest one on a tie).</summary>
    public decimal BestCompatiblePrice { get; set; }
    public List<RankedComponent> Recommendations { get; set; } = new();
}