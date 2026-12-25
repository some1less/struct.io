using System.Globalization;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;
using Struct.DAL.Repositories.Interfaces;

namespace Struct.BLL.Core.Recommendation;

/// <summary>The minimum budget of a pick (a game, a task, pinned parts): the price of the cheapest complete build that meets
/// its minimums.</summary>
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
        ICompatibilityEngine compatibility, RecommendationSettings settings, Func<Component, bool>? allowed = null,
        IReadOnlyList<Component>? pinned = null)
    {
        var problem = new BuildProblem(candidates, profile, Purpose.Gaming, 0) { Pinned = pinned ?? [] };
        var start = problem.StartBuild();
        // CPU and GPU first, as they decide what else fits.
        var pools = profile.Sequence.Where(c => !problem.IsPinned(c)).OrderBy(c => c is Category.Cpu or Category.Gpu ? 0 : 1)
            .Select(c => candidates[c].Where(p => allowed?.Invoke(p) ?? true).OrderBy(p => p.Price).ToList()).ToList();
        // Nothing to check without pins: a part alone fits.
        if (problem.Pinned.Count > 0)
        {
            if (!problem.IsPinned(Category.Cpu)) start.Assign(LowestPowerStandIn(candidates[Category.Cpu]));
            foreach (var pool in pools) pool.RemoveAll(p => !compatibility.CheckCompatibility(start, p).IsCompatible);
        }

        return Cheapest(pools, start, problem.Pinned.Sum(p => p.Price), compatibility, problem.PsuFloorWatts()) is { } price
            ? Math.Max(Math.Ceiling(price / 100) * 100, settings.MinBudget)
            : null;
    }

    // While there is no CPU the power check assumes 65 W, more than some draw, and would drop parts that fit with those.
    // Every build of the search replaces it with a real CPU.
    private static Component LowestPowerStandIn(IReadOnlyList<Component> cpus) => new()
    {
        Name = "",
        Brand = "",
        Category = Category.Cpu,
        TechnicalSpecs = new()
        {
            [Spec.Tdp] = cpus.Select(c => SpecReader.GetNumber(c.TechnicalSpecs, Spec.Tdp, 65)).DefaultIfEmpty(65).Min()
                .ToString(CultureInfo.InvariantCulture)
        }
    };

    /// <param name="pools">Per free slot, cheapest first.</param>
    private static decimal? Cheapest(List<List<Component>> pools, BuildContext start, decimal startPrice,
        ICompatibilityEngine compatibility, double? psuFloor)
    {
        DropPartnerless(pools, start, compatibility);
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
        Search(0, start, startPrice);
        return best == decimal.MaxValue ? null : best;
    }

    // Nothing prunes by price before the first build, so a part that can never be in one must go now.
    private static void DropPartnerless(List<List<Component>> pools, BuildContext start, ICompatibilityEngine compatibility)
    {
        bool HasNoPartner(Component part, int slot)
        {
            var build = start.Clone();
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
