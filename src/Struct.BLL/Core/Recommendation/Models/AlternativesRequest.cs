namespace Struct.BLL.Core.Recommendation.Models;

/// <summary>A build and what it was asked for, as in <see cref="RecommendationRequest"/>.</summary>
public class AlternativesRequest
{
    public int[] ComponentIds { get; set; } = [];
    public Purpose Purpose { get; set; } = Purpose.Gaming;
    public string[] Games { get; set; } = [];
    public string[] Tasks { get; set; } = [];
}
