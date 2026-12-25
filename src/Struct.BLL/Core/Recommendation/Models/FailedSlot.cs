namespace Struct.BLL.Core.Recommendation.Models;

/// <summary>
/// A category the engine could not fill, with the reason. Collected so partial builds report
/// every missing slot instead of only the last failure overwriting <see cref="RecommendationResult.Message"/>.
/// </summary>
public class FailedSlot
{
    public string Category { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    /// <summary>The pinned parts no part of the category fits; empty when they are not the cause.</summary>
    public int[] BlockedByIds { get; set; } = [];
}
