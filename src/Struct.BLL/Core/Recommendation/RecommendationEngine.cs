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

        var pinned = await LoadPinnedAsync(request);
        var solution = _solver.Solve(new BuildProblem(candidates, profile, purpose, request.Budget) { Pinned = pinned });

        var result = new RecommendationResult
        {
            Purpose = purpose,
            TotalBudget = request.Budget,
            ActualTotalPrice = solution.TotalPrice,
            IsSuccess = solution.FailedSlots.Count == 0,
            FailedSlots = solution.FailedSlots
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
              + (pinned.Count > 0 ? $" Pinned parts use {Money.Zl(pinned.Sum(p => p.Price))} of the {Money.Zl(request.Budget)} budget." : "");

        return result;
    }

    private async Task<List<Component>> LoadPinnedAsync(RecommendationRequest request)
    {
        var pinned = new List<Component>();
        var build = new BuildContext();
        foreach (var id in request.PinnedComponentIds.Distinct())
        {
            var part = await _repository.GetByIdAsync(id)
                       ?? throw new InvalidPinnedPartsException($"Pinned component {id} does not exist.");
            if (part.Price <= 0)
                throw new InvalidPinnedPartsException($"Pinned part {part.Name} has no valid price.");
            if (build[part.Category] != null)
                throw new InvalidPinnedPartsException($"Two pinned parts compete for the {BuildContext.SlotOf(part.Category)} slot.");
            build.Assign(part);
            pinned.Add(part);
        }

        // Only the whole set: a part of it can fail on its own (without the CPU the power check assumes 65 W).
        // Any pinned part will do as the candidate, it is already in the build.
        if (pinned.Count > 0 && _compatibility.CheckCompatibility(build, pinned[0]) is { IsCompatible: false } check)
            throw new InvalidPinnedPartsException($"Pinned parts are not compatible: {string.Join(" ", check.Violations)}");

        var total = pinned.Sum(p => p.Price);
        if (total > request.Budget)
            throw new InvalidPinnedPartsException(
                $"Pinned parts cost {Money.Zl(total)}, {Money.Zl(total - request.Budget)} more than the {Money.Zl(request.Budget)} budget.");
        return pinned;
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
