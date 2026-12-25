using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.DAL.Models;
using Struct.DAL.Repositories.Interfaces;

namespace Struct.BLL.Core.Recommendation;

/// <summary>The minimum budget of a pick (a game, a task): the price of the cheapest complete build that meets its minimums.</summary>
public static class CheapestBuild
{
    public static async Task<Dictionary<Category, IReadOnlyList<Component>>> CandidatesAsync(IComponentRepository repository,
        PurposeProfile profile, IBenchmarkProvider benchmarks)
    {
        var candidates = new Dictionary<Category, IReadOnlyList<Component>>();
        foreach (var category in profile.Sequence)
            candidates[category] = (await repository.GetByCategoryAsync(category, 1, 5000))
                .Where(p => PartFloors.IsCandidate(p, profile.Floors, benchmarks)).ToList();
        return candidates;
    }

    /// <returns>Rounded up to 100 zł and never below the engine's minimum; null when no complete build exists.</returns>
    public static decimal? MinBudget(IReadOnlyDictionary<Category, IReadOnlyList<Component>> candidates, PurposeProfile profile,
        ICompatibilityEngine compatibility, RecommendationSettings settings, Func<Component, bool>? allowed = null)
    {
        var psuFloor = new BuildProblem(candidates, profile, Purpose.Gaming, 0).PsuFloorWatts();
        // CPU and GPU first, as they decide what else fits.
        var pools = profile.Sequence.OrderBy(c => c is Category.Cpu or Category.Gpu ? 0 : 1)
            .Select(c => candidates[c].Where(p => allowed?.Invoke(p) ?? true).OrderBy(p => p.Price).ToList()).ToList();
        return Cheapest(pools, compatibility, psuFloor) is { } price
            ? Math.Max(Math.Ceiling(price / 100) * 100, settings.MinBudget)
            : null;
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
