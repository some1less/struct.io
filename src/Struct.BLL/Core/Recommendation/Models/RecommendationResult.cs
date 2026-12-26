using Struct.BLL.Core.Compatibility;

namespace Struct.BLL.Core.Recommendation.Models;

public class RecommendationResult
{
    public Purpose Purpose { get; set; }
    public decimal TotalBudget { get; set; }
    public decimal ActualTotalPrice { get; set; }
    public bool IsSuccess { get; set; }
    public string Message { get; set; } = string.Empty;

    /// <summary>The budget of the cheapest complete build around the pinned parts, when this build is incomplete
    /// and that is above the request's budget; else null. With games it pays for their minimums too, unlike in the 400 answer.</summary>
    public decimal? MinBudget { get; set; }
    public PowerFacts? Power { get; set; }
    public List<SlotRecommendation> Slots { get; set; } = new();
    public List<FailedSlot> FailedSlots { get; set; } = new();
    public string[] Games { get; set; } = [];

    /// <summary>Picked games whose minimum requirements the shown build misses.</summary>
    public string[] UnmetGames { get; set; } = [];
    public string[] Tasks { get; set; } = [];

    /// <summary>Picked tasks whose minimums a pinned part misses.</summary>
    public string[] UnmetTasks { get; set; } = [];
}