using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.DAL.Models;
using Struct.DAL.Repositories.Interfaces;

namespace Struct.BLL.Core.Recommendation.Tasks;

/// <summary>With work tasks picked, builds with their profile. Without tasks it is the inner engine.</summary>
public class TaskRecommendationEngine : IRecommendationEngine
{
    private readonly IRecommendationEngine _inner;
    private readonly IComponentRepository _repository;
    private readonly ICompatibilityEngine _compatibility;
    private readonly IBuildSolver _solver;
    private readonly IPerformanceScorer _scorer;
    private readonly IBenchmarkProvider _benchmarks;
    private readonly RecommendationSettings _settings;
    private readonly TaskSettings _tasks;

    public TaskRecommendationEngine(IRecommendationEngine inner, IComponentRepository repository, ICompatibilityEngine compatibility,
        IBuildSolver solver, IPerformanceScorer scorer, IBenchmarkProvider benchmarks, RecommendationSettings settings, TaskSettings tasks)
    {
        _inner = inner;
        _repository = repository;
        _compatibility = compatibility;
        _solver = solver;
        _scorer = scorer;
        _benchmarks = benchmarks;
        _settings = settings;
        _tasks = tasks;
    }

    public async Task<RecommendationResult> GenerateRecommendationAsync(RecommendationRequest request)
    {
        if (request.Tasks.Length == 0) return await _inner.GenerateRecommendationAsync(request);

        var ids = request.Tasks.Distinct().ToArray();
        var tasks = ids.Select(_tasks.Get).ToList();
        // An id that does not exist is rejected by the engine below.
        var pinned = new List<Component>();
        foreach (var id in request.PinnedComponentIds.Distinct())
            if (await _repository.GetByIdAsync(id) is { } part) pinned.Add(part);

        var (purpose, profile) = TaskProfile.Compose(_settings, tasks, pinned);
        var settings = _settings with
        {
            Profiles = new Dictionary<Purpose, PurposeProfile>(_settings.Profiles) { [purpose] = profile }
        };
        var result = await new RecommendationEngine(_repository, _compatibility, _solver, _scorer, _benchmarks, settings)
            .GenerateRecommendationAsync(new RecommendationRequest
            {
                Budget = request.Budget, Purpose = purpose, PinnedComponentIds = request.PinnedComponentIds
            });

        result.Purpose = Purpose.Work;
        result.Tasks = ids;
        result.UnmetTasks = tasks.Where(t => pinned.Any(p => !PartFloors.Passes(p, t.Raise(new PartFloorSettings()))))
            .Select(t => t.Id).ToArray();
        return result;
    }
}
