using Mapster;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring;
using Struct.BLL.Core.Specs;
using Struct.BLL.DTOs;
using Struct.DAL.Models;
using Struct.DAL.Repositories.Interfaces;

namespace Struct.BLL.Core.Recommendation;

/// <summary>Loads the candidates for the purpose's profile, runs the build solver and shapes the API result.</summary>
public class RecommendationEngine : IRecommendationEngine
{
    private readonly IComponentRepository _repository;
    private readonly IBuildSolver _solver;
    private readonly IPerformanceScorer _scorer;
    private readonly ICompatibilityEngine _compatibility;
    private readonly RecommendationSettings _settings;

    public RecommendationEngine(IComponentRepository repository, IBuildSolver solver, IPerformanceScorer scorer,
        ICompatibilityEngine compatibility, RecommendationSettings settings)
    {
        _repository = repository;
        _solver = solver;
        _scorer = scorer;
        _compatibility = compatibility;
        _settings = settings;
    }

    public async Task<RecommendationResult> GenerateRecommendationAsync(RecommendationRequest request)
    {
        var purpose = request.Purpose;
        var profile = _settings.Profiles[purpose];

        var candidates = new Dictionary<Category, IReadOnlyList<Component>>();
        foreach (var category in profile.Sequence)
            candidates[category] = (await _repository.GetByCategoryAsync(category, 1, 5000)).ToList();

        var solution = _solver.Solve(new BuildProblem(candidates, profile, purpose, request.Budget));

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

            var (overallRank, overallCount, bestPrice) = Rank(solution, chosen, candidates[category], purpose);

            result.Slots.Add(new SlotRecommendation
            {
                OverallRank = overallRank,
                OverallCount = overallCount,
                BestCompatiblePrice = bestPrice,
                Category = category.ToString(),
                AllocatedBudget = Math.Round(solution.AllocatedBudgets[category], 2, MidpointRounding.AwayFromZero),
                PriceShare = solution.TotalPrice == 0 ? 0 : Math.Round(chosen.Price / solution.TotalPrice, 3, MidpointRounding.AwayFromZero),
                Recommendations = new List<RankedComponent>
                {
                    new RankedComponent
                    {
                        Rank = 1,
                        Component = chosen.Adapt<ComponentDto>(),
                        PerformanceScore = Math.Round(PerformanceScorer.Display(_scorer.CalculateScore(chosen, purpose)), 3)
                    }
                }
            });
        }

        var psuWatts = SpecReader.GetNumber(solution.Build.Psu?.TechnicalSpecs, Spec.Wattage, 0);
        if (psuWatts > 0)
            result.Power = new PowerFacts
            {
                PsuWatts = psuWatts,
                RequiredWatts = Math.Ceiling(_compatibility.RequiredWattage(solution.Build))
            };

        result.Message = result.IsSuccess
            ? "Build generated successfully."
            : $"Incomplete build: could not fill {string.Join(", ", result.FailedSlots.Select(f => f.Category))}.";

        return result;
    }

    // Swaps only this slot in the final build; the chosen part always counts.
    private (int OverallRank, int OverallCount, decimal BestPrice) Rank(
        BuildSolution solution, Component chosen, IReadOnlyList<Component> candidates, Purpose purpose)
    {
        var compatible = candidates
            .Where(x => ReferenceEquals(x, chosen) || _compatibility.CheckCompatibility(solution.Build, x).IsCompatible)
            .Select(x => (Score: _scorer.CalculateScore(x, purpose), x.Price))
            .ToList();
        var chosenScore = _scorer.CalculateScore(chosen, purpose);
        var best = compatible.OrderByDescending(x => x.Score).ThenBy(x => x.Price).First();

        return (1 + compatible.Count(x => x.Score > chosenScore), compatible.Count, best.Price);
    }
}
