using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.DAL.Repositories.Interfaces;

namespace Struct.BLL.Core.Recommendation.Games;

public record GameBudget(string Id, string Name, decimal MinBudget);

/// <summary>The lowest budget of each game, computed once: the price of the cheapest complete build that meets its minimums.</summary>
public class GameBudgets
{
    public IReadOnlyList<GameBudget> Games { get; private set; } = [];

    /// <returns>Ids of the games no build satisfies; they are left out of <see cref="Games"/>.</returns>
    public async Task<IReadOnlyList<string>> ComputeAsync(GameCatalog catalog, IComponentRepository repository,
        ICompatibilityEngine compatibility, IBenchmarkProvider benchmarks, RecommendationSettings settings)
    {
        var profile = settings.Profiles[Purpose.Gaming];
        var candidates = await CheapestBuild.CandidatesAsync(repository, profile, benchmarks);

        var games = new List<GameBudget>();
        var leftOut = new List<string>();
        foreach (var game in catalog.All)
        {
            if (CheapestBuild.MinBudget(candidates, profile, compatibility, settings, p => GameMinimums.Meets(p, game, benchmarks)) is { } min)
                games.Add(new GameBudget(game.Id, game.Name, min));
            else
                leftOut.Add(game.Id);
        }

        Games = games;
        return leftOut;
    }
}
