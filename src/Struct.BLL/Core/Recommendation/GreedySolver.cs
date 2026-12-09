using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation;

/// <summary>
/// Baseline: fills slots in the profile's sequence, each with the best-scoring compatible part within its
/// slot budget (weight share × tolerance, capped by what is left of the total), as long as what is left after it
/// still pays for the cheapest part, fitting the build with it, of every slot still empty: the later ones and those
/// already skipped, so local search can fill them. A slot's leftover or overspend cascades onto the remaining slots
/// in proportion to their weights.
/// </summary>
public class GreedySolver : IBuildSolver
{
    private readonly ICompatibilityEngine _compatibilityEngine;
    private readonly IPerformanceScorer _scorer;
    private readonly RecommendationSettings _settings;

    public GreedySolver(ICompatibilityEngine compatibilityEngine, IPerformanceScorer scorer, RecommendationSettings settings)
    {
        _compatibilityEngine = compatibilityEngine;
        _scorer = scorer;
        _settings = settings;
    }

    public BuildSolution Solve(BuildProblem problem)
    {
        var sequence = problem.Profile.Sequence;
        var weights = problem.Profile.Weights;
        var solution = new BuildSolution
        {
            Build = problem.StartBuild(),
            AllocatedBudgets = problem.NominalBudgets()
        };
        var budgets = solution.AllocatedBudgets;
        decimal spent = problem.Pinned.Sum(p => p.Price);

        for (int i = 0; i < sequence.Count; i++)
        {
            var category = sequence[i];
            if (problem.IsPinned(category)) continue;
            decimal slotBudget = budgets[category];
            decimal maxPrice = Math.Max(0, Math.Min(slotBudget * problem.Profile.SlotTolerances.GetValueOrDefault(category, _settings.SlotBudgetTolerance), problem.Budget - spent));

            var best = problem.Candidates[category]
                .Where(c => c.Price <= maxPrice)
                .Where(c => _compatibilityEngine.CheckCompatibility(solution.Build, c).IsCompatible)
                .OrderByDescending(c => _scorer.CalculateScore(c, problem.Purpose)).ThenBy(c => c.Price).ThenBy(c => c.Id)
                .FirstOrDefault(c => c.Price + Reserve(problem, With(solution.Build, c)) <= problem.Budget - spent);

            if (best == null)
            {
                solution.FailedSlots.Add(new FailedSlot
                {
                    Category = category.ToString(),
                    Reason = $"Could not find a compatible {category} within {Money.Zl(slotBudget)}."
                });
                continue;
            }

            solution.Build.Assign(best);
            spent += best.Price;

            var remaining = sequence.Skip(i + 1).Where(c => !problem.IsPinned(c)).ToList();
            double remainingWeight = remaining.Sum(c => weights[c]);
            if (remainingWeight <= 0) continue;
            foreach (var next in remaining)
                budgets[next] += (slotBudget - best.Price) * (decimal)(weights[next] / remainingWeight);
        }

        RightSizePsu(problem, solution.Build);
        return solution;
    }

    /// <summary>Swaps an oversized free PSU for a fitting one that costs no more (best score), else the cheapest one the budget allows.</summary>
    public bool RightSizePsu(BuildProblem problem, BuildContext build)
    {
        if (problem.PsuFloorWatts() is not { } floor || build.Psu is not { } current
            || !_compatibilityEngine.PsuOversized(build, floor)) return false;

        var fitting = problem.Candidates[Category.Psu].Where(c => _compatibilityEngine.Fits(build, c, floor)).ToList();
        var pick = fitting.Where(c => c.Price <= current.Price)
                .OrderByDescending(c => _scorer.CalculateScore(c, problem.Purpose)).ThenBy(c => c.Price).ThenBy(c => c.Id).FirstOrDefault()
            ?? fitting.Where(c => build.Components.Sum(x => x.Price) - current.Price + c.Price <= problem.Budget)
                .OrderBy(c => c.Price).FirstOrDefault();
        if (pick == null) return false;

        build.Assign(pick);
        return true;
    }

    /// <summary>What the cheapest compatible part of every slot still empty in <paramref name="build"/> costs.</summary>
    // shortcut: each empty slot is priced alone against the build, not against the other empty slots
    // (the cheapest board may not fit the cheapest case); the local-search repair move covers what this misses.
    internal decimal Reserve(BuildProblem problem, BuildContext build) =>
        // A slot with no compatible part reserves 0: it fails either way.
        problem.Profile.Sequence.Where(c => build[c] == null).Sum(next => problem.Candidates[next].OrderBy(c => c.Price)
            .FirstOrDefault(c => _compatibilityEngine.CheckCompatibility(build, c).IsCompatible)?.Price ?? 0);

    private static BuildContext With(BuildContext build, Component pick)
    {
        var trial = build.Clone();
        trial.Assign(pick);
        return trial;
    }
}
