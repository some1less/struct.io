using Mapster;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.DTOs;
using Struct.DAL.Models;
using Struct.DAL.Repositories.Interfaces;

namespace Struct.BLL.Core.Recommendation;

/// <summary>Loads the candidates for the purpose's profile, runs the build solver and shapes the API result.</summary>
public class RecommendationEngine : IRecommendationEngine
{
    private readonly IComponentRepository _repository;
    private readonly ICompatibilityEngine _compatibility;
    private readonly IBuildSolver _solver;
    private readonly IPerformanceScorer _scorer;
    private readonly IBenchmarkProvider _benchmarks;
    private readonly RecommendationSettings _settings;

    public RecommendationEngine(IComponentRepository repository, ICompatibilityEngine compatibility, IBuildSolver solver, IPerformanceScorer scorer,
        IBenchmarkProvider benchmarks, RecommendationSettings settings)
    {
        _repository = repository;
        _compatibility = compatibility;
        _solver = solver;
        _scorer = scorer;
        _benchmarks = benchmarks;
        _settings = settings;
    }

    public Task<RecommendationResult> GenerateRecommendationAsync(RecommendationRequest request) =>
        BuildAsync(request, request.Purpose, _settings.Profiles[request.Purpose]);

    /// <summary>The same build, with the scoring purpose and the profile given by the caller.</summary>
    public async Task<RecommendationResult> BuildAsync(RecommendationRequest request, Purpose purpose, PurposeProfile profile)
    {
        var candidates = new Dictionary<Category, IReadOnlyList<Component>>();
        foreach (var category in profile.Sequence)
        {
            var parts = (await _repository.GetByCategoryAsync(category, 1, 5000)).ToList();
            candidates[category] = parts.Where(p => PartFloors.IsCandidate(p, profile.Floors, _benchmarks)).ToList();
        }

        var pinned = await PinnedParts.LoadAsync(_repository, _compatibility, request.PinnedComponentIds);
        var pinnedPrice = pinned.Sum(p => p.Price);
        // Null when money is not the reason: no budget completes the pins, or one not above the request's would.
        decimal? MinBudget() =>
            CheapestBuild.MinBudget(candidates, profile, _compatibility, _settings, pinned: pinned) is { } min && min > request.Budget
                ? min
                : null;

        if (pinnedPrice > request.Budget)
            throw new InvalidPinnedPartsException(
                $"Pinned parts cost {Money.Zl(pinnedPrice)}, {Money.Zl(pinnedPrice - request.Budget)} more than the {Money.Zl(request.Budget)} budget.",
                MinBudget());

        var solution = _solver.Solve(new BuildProblem(candidates, profile, purpose, request.Budget) { Pinned = pinned });

        foreach (var failed in solution.FailedSlots)
            BlamePins(failed, candidates[Enum.Parse<Category>(failed.Category)], pinned);

        var result = new RecommendationResult
        {
            Purpose = purpose,
            TotalBudget = request.Budget,
            ActualTotalPrice = solution.TotalPrice,
            IsSuccess = solution.FailedSlots.Count == 0,
            FailedSlots = solution.FailedSlots,
            MinBudget = solution.FailedSlots.Count == 0 ? null : MinBudget()
        };

        foreach (var category in profile.Sequence)
        {
            var chosen = solution.Build[category];
            if (chosen == null) continue;

            var (overallRank, overallCount) = Rank(solution, chosen, candidates[category], purpose);

            result.Slots.Add(new SlotRecommendation
            {
                OverallRank = overallRank,
                OverallCount = overallCount,
                Category = category.ToString(),
                IsPinned = pinned.Contains(chosen),
                AllocatedBudget = Math.Round(solution.AllocatedBudgets[category], 2, MidpointRounding.AwayFromZero),
                PriceShare = solution.TotalPrice == 0 ? 0 : Math.Round(chosen.Price / solution.TotalPrice, 3, MidpointRounding.AwayFromZero),
                Recommendations = new List<RankedComponent>
                {
                    new RankedComponent
                    {
                        Rank = 1,
                        Component = chosen.Adapt<ComponentDto>(),
                        PerformanceScore = Math.Round(PerformanceScorer.Display(_scorer.CalculateScore(chosen, purpose)), 3),
                        ScoreSource = _scorer.SourceOf(chosen)
                    }
                }
            });
        }

        var power = _compatibility.Power(solution.Build);
        if (power is { PsuWatts: > 0 })
        {
            power.RequiredWatts = Math.Ceiling(power.RequiredWatts);
            result.Power = power;
        }

        result.Message = result.IsSuccess
            ? "Build generated successfully."
            : $"Incomplete build: could not fill {string.Join(", ", result.FailedSlots.Select(f => f.Category))}."
              + (pinned.Count > 0 ? $" Pinned parts use {Money.Zl(pinnedPrice)} of the {Money.Zl(request.Budget)} budget." : "");

        return result;
    }

    // A solver only says the budget was too small; when the pins rule out every part of the slot, no budget helps.
    private void BlamePins(FailedSlot failed, IReadOnlyList<Component> candidates, List<Component> pinned)
    {
        bool Blocks(IEnumerable<Component> parts)
        {
            var build = new BuildContext();
            foreach (var part in parts) build.Assign(part);
            return !candidates.Any(c => _compatibility.CheckCompatibility(build, c).IsCompatible);
        }

        if (Blocks([]) || !Blocks(pinned)) return;
        var causes = pinned.Where(p => Blocks([p])).ToList();
        if (causes.Count == 0) causes = pinned;
        failed.BlockedByIds = causes.Select(p => p.Id).ToArray();
        failed.Reason = $"No {failed.Category} we can recommend fits {string.Join(" and ", causes.Select(p => p.Name))}.";
    }

    // Swaps only this slot in the final build. Only parts scored the same way as the chosen one are compared;
    // the chosen part is matched by Id (a pinned part is a different instance) and counted once.
    private (int OverallRank, int OverallCount) Rank(
        BuildSolution solution, Component chosen, IReadOnlyList<Component> candidates, Purpose purpose)
    {
        var source = _scorer.SourceOf(chosen);
        var chosenScore = _scorer.CalculateScore(chosen, purpose);
        var others = candidates
            .Where(x => x.Id != chosen.Id
                        && _scorer.SourceOf(x) == source
                        && _compatibility.CheckCompatibility(solution.Build, x).IsCompatible)
            .Select(x => _scorer.CalculateScore(x, purpose))
            .ToList();

        return (1 + others.Count(x => x > chosenScore), others.Count + 1);
    }
}
