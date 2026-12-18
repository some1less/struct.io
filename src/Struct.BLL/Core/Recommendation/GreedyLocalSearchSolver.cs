using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation;

/// <summary>
/// Greedy construction, then local search on (filled slots, <see cref="BuildObjective"/>) in two phases.
/// Completion fills an empty slot, alone or together with a change to one filled slot that frees the money or makes
/// it fit (repair, e.g. a cheaper GPU so the CPU fits). A fill must leave the cheapest part of every other empty slot
/// affordable (greedy's reserve) while any fill can; among those, a fill that gains is ranked like an upgrade, per extra
/// złoty, and one that only fits by giving up objective by the least loss. It runs first because a missing slot
/// outweighs any score (as in the exact solver) and upgrades would spend what a repair needs.
/// Improvement then changes one slot at a time: a free move with a gain first, then the most Δobjective per extra
/// złoty, so leftover money goes where it buys the most, not on one pricey part. A free CPU or GPU also moves together
/// with every PSU, because a bigger part often fits only with a bigger PSU and a PSU alone gains nothing; a free CPU
/// also moves together with every cooler, because a hotter CPU needs a stronger cooler in the same move.
/// When no such move is left, an exchange buys an upgrade the leftover cannot pay with a cheaper part in another slot.
/// </summary>
public class GreedyLocalSearchSolver : IBuildSolver
{
    private readonly GreedySolver _greedy;
    private readonly ICompatibilityEngine _compatibilityEngine;
    private readonly BuildObjective _objective;

    public GreedyLocalSearchSolver(GreedySolver greedy, ICompatibilityEngine compatibilityEngine, BuildObjective objective)
    {
        _greedy = greedy;
        _compatibilityEngine = compatibilityEngine;
        _objective = objective;
    }

    public BuildSolution Solve(BuildProblem problem)
    {
        var solution = _greedy.Solve(problem);
        var build = solution.Build;

        // (filled, objective) rises with every move and no move empties a slot ⇒ each loop terminates
        while (BestMove(problem, build, FillMoves(problem, build), keepReserve: true) is { } fill)
            foreach (var part in fill) build.Assign(part);
        _greedy.RightSizePsu(problem, build);
        // shortcut: at most 3 rounds, since a right-size lowers the objective and could in theory cycle with the upgrades; raise it if a run still ends with unspent money after a right-size.
        for (int round = 0; round < 3; round++)
        {
            while ((BestMove(problem, build, SingleMoves(problem)) ?? BestMove(problem, build, ExchangeMoves(problem, build))) is { } move)
                foreach (var part in move) build.Assign(part);
            if (!_greedy.RightSizePsu(problem, build)) break;
        }

        solution.FailedSlots.RemoveAll(f => build[Enum.Parse<Category>(f.Category)] != null);
        return solution;
    }

    private static IEnumerable<Component[]> SingleMoves(BuildProblem problem)
    {
        var free = problem.Profile.Sequence.Where(c => !problem.IsPinned(c)).ToList();
        var singles = free.SelectMany(category => problem.Candidates[category]).Select(part => new[] { part });
        var pairs = Enumerable.Empty<Component[]>();
        if (free.Contains(Category.Psu))
            pairs = from category in free.Where(c => c is Category.Cpu or Category.Gpu)
                    from part in problem.Candidates[category]
                    from psu in problem.Candidates[Category.Psu]
                    select new[] { part, psu };
        if (free.Contains(Category.Cpu) && free.Contains(Category.Cooler))
            pairs = pairs.Concat(from cpu in problem.Candidates[Category.Cpu]
                                 from cooler in problem.Candidates[Category.Cooler]
                                 select new[] { cpu, cooler });
        return singles.Concat(pairs);
    }

    // An upgrade the leftover cannot pay, together with a cheaper part in another slot. Each side keeps only the parts
    // that no cheaper part of its slot matches on the objective: any other part costs more for no more gain.
    private IEnumerable<Component[]> ExchangeMoves(BuildProblem problem, BuildContext build)
    {
        var free = problem.Profile.Sequence.Where(c => !problem.IsPinned(c) && build[c] != null).ToList();
        decimal left = problem.Budget - build.Components.Sum(c => c.Price);
        double current = _objective.Evaluate(build, problem.Profile.Weights, problem.Purpose);
        var ups = free.SelectMany(c => Front(problem, build, c, p => p.Price - build[c]!.Price > left, current)).ToList();
        var downs = free.SelectMany(c => Front(problem, build, c, p => p.Price < build[c]!.Price, double.NegativeInfinity)).ToList();
        return from up in ups from down in downs where down.Category != up.Category select new[] { up, down };
    }

    private IEnumerable<Component> Front(BuildProblem problem, BuildContext build, Category category, Func<Component, bool> priced, double above)
    {
        foreach (var part in problem.Candidates[category].Where(priced).OrderBy(p => p.Price))
        {
            if (!_compatibilityEngine.CheckCompatibility(build, part).IsCompatible) continue;
            var trial = build.Clone();
            trial.Assign(part);
            double value = _objective.Evaluate(trial, problem.Profile.Weights, problem.Purpose);
            if (value <= above) continue;
            above = value;
            yield return part;
        }
    }

    private static IEnumerable<Component[]> FillMoves(BuildProblem problem, BuildContext build)
    {
        var free = problem.Profile.Sequence.Where(c => !problem.IsPinned(c)).ToList();
        var fills = free.Where(c => build[c] == null).SelectMany(c => problem.Candidates[c]).ToList();
        var swaps = free.Where(c => build[c] != null).SelectMany(c => problem.Candidates[c]);
        return fills.Select(fill => new[] { fill })
            .Concat(from swap in swaps from fill in fills select new[] { swap, fill });
    }

    /// <summary>The best-ranked move; with <paramref name="keepReserve"/>, the best one that leaves the cheapest compatible
    /// part of every other empty slot affordable, if any move does.</summary>
    private Component[]? BestMove(BuildProblem problem, BuildContext build, IEnumerable<Component[]> moves, bool keepReserve = false)
    {
        var weights = problem.Profile.Weights;
        var psuFloor = problem.PsuFloorWatts();
        double current = _objective.Evaluate(build, weights, problem.Purpose);
        decimal total = build.Components.Sum(c => c.Price);
        (int Filled, int Free, double Gain) bestRank = default, keptRank = default;
        Component[]? best = null, kept = null;
        // The reserve without compatibility, a lower bound of it: a cheap test before the full one.
        var cheapest = keepReserve
            ? problem.Profile.Sequence.ToDictionary(c => c, c => problem.Candidates[c].Select(p => p.Price).DefaultIfEmpty(0).Min())
            : null;

        foreach (var move in moves)
        {
            // By reference: catalog rows outside the database (harness, tests) all carry Id 0.
            if (move.Any(part => ReferenceEquals(part, build[part.Category]))) continue;
            decimal extra = move.Sum(part => part.Price - (build[part.Category]?.Price ?? 0));
            if (total + extra > problem.Budget) continue;

            var trial = build.Clone();
            foreach (var part in move) trial.Assign(part);
            int filled = move.Count(part => build[part.Category] == null);
            double delta = _objective.Evaluate(trial, weights, problem.Purpose) - current;
            // Equal objective at a lower cost counts: (objective, -cost) still rises with every move, so the loop ends.
            if (filled == 0 && (delta < 0 || (delta == 0 && extra >= 0))) continue;

            // Only a move that loses nothing counts as free: else the repair that saves the most money would win.
            var rank = delta >= 0 ? (filled, extra <= 0 ? 1 : 0, extra <= 0 ? delta : delta / (double)extra) : (filled, -1, delta);
            bool better = rank.CompareTo(bestRank) > 0;
            bool keep = cheapest != null && rank.CompareTo(keptRank) > 0
                && total + extra + problem.Profile.Sequence.Where(c => trial[c] == null).Sum(c => cheapest[c]) <= problem.Budget;
            if (!better && !keep) continue;

            // The trial already holds the whole move, so re-assigning one part validates the whole new build; the cap needs the PSU part.
            if (!_compatibilityEngine.Fits(trial, move.FirstOrDefault(p => p.Category == Category.Psu) ?? move[^1], psuFloor)) continue;

            if (better) (bestRank, best) = (rank, move);
            if (keep && total + extra + _greedy.Reserve(problem, trial) <= problem.Budget) (keptRank, kept) = (rank, move);
        }

        return kept ?? best;
    }
}
