using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.DAL.Models;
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
        var candidates = new Dictionary<Category, IReadOnlyList<Component>>();
        foreach (var category in profile.Sequence)
            candidates[category] = (await repository.GetByCategoryAsync(category, 1, 5000))
                .Where(p => PartFloors.IsCandidate(p, profile.Floors, benchmarks))
                .OrderBy(p => p.Price).ToList();
        var psuFloor = new BuildProblem(candidates, profile, Purpose.Gaming, 0).PsuFloorWatts();
        // CPU and GPU first, as they decide what else fits.
        var order = profile.Sequence.OrderBy(c => c is Category.Cpu or Category.Gpu ? 0 : 1).ToList();

        var games = new List<GameBudget>();
        var leftOut = new List<string>();
        foreach (var game in catalog.All)
        {
            var pools = order.Select(c => candidates[c].Where(p => GameMinimums.Meets(p, game, benchmarks)).ToList()).ToList();
            if (Cheapest(pools, compatibility, psuFloor) is { } price)
                games.Add(new GameBudget(game.Id, game.Name, Math.Max(Math.Ceiling(price / 100) * 100, settings.MinBudget)));
            else
                leftOut.Add(game.Id);
        }

        Games = games;
        return leftOut;
    }

    /// <param name="pools">Per slot, cheapest first.</param>
    private static decimal? Cheapest(List<List<Component>> pools, ICompatibilityEngine compatibility, double? psuFloor)
    {
        DropPartnerless(pools, compatibility);
        if (pools.Any(p => p.Count == 0)) return null;
        var rest = new decimal[pools.Count + 1];
        for (int i = pools.Count - 1; i >= 0; i--) rest[i] = rest[i + 1] + pools[i][0].Price;

        var best = decimal.MaxValue;
        void Search(int i, BuildContext build, decimal spent)
        {
            if (i == pools.Count)
            {
                best = spent;
                return;
            }

            foreach (var part in pools[i])
            {
                if (spent + part.Price + rest[i + 1] >= best) break;
                if (!compatibility.Fits(build, part, psuFloor)) continue;
                var next = build.Clone();
                next.Assign(part);
                Search(i + 1, next, spent + part.Price);
            }
        }

        // shortcut: only pairs are checked up front. Parts that fail only three or more together (PSU against CPU + GPU)
        // are walked combination by combination until the first build is found; memoize if a catalog gets there.
        Search(0, new BuildContext(), 0);
        return best == decimal.MaxValue ? null : best;
    }

    // Nothing prunes by price before the first build, so a part that can never be in one must go now.
    private static void DropPartnerless(List<List<Component>> pools, ICompatibilityEngine compatibility)
    {
        bool HasNoPartner(Component part, int slot)
        {
            var build = new BuildContext();
            build.Assign(part);
            return pools.Where((_, i) => i != slot)
                .Any(pool => !pool.Any(other => compatibility.CheckCompatibility(build, other).IsCompatible));
        }

        int dropped;
        do
        {
            dropped = 0;
            for (int i = 0; i < pools.Count; i++) dropped += pools[i].RemoveAll(part => HasNoPartner(part, i));
        } while (dropped > 0);
    }
}
