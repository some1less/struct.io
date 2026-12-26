namespace Struct.BLL.Core.Recommendation;

/// <summary>The pinned parts of a request cannot start a build; the API answers 400 with the message.</summary>
public class InvalidPinnedPartsException(string message, decimal? minBudget = null) : Exception(message)
{
    /// <summary>Set when the pins cost more than the budget: as <see cref="Models.RecommendationResult.MinBudget"/>.</summary>
    public decimal? MinBudget { get; } = minBudget;
}
