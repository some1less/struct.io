namespace Struct.BLL.Core.Recommendation.Models;

public class RecommendationRequest
{
    public decimal Budget { get; set; }
    
    /* Gaming (default), Work, Office*/
    public Purpose Purpose { get; set; } = Purpose.Gaming;

    /// <summary>Parts the user fixed; the build is completed around them.</summary>
    public int[] PinnedComponentIds { get; set; } = [];

    /// <summary>Game ids; Gaming only. Empty changes nothing.</summary>
    public string[] Games { get; set; } = [];
}