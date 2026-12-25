using Struct.BLL.Core.Recommendation.Models;
using Struct.DAL.Models;
using Struct.DAL.Repositories.Interfaces;

namespace Struct.BLL.Core.Recommendation.Tasks;

/// <summary>With work tasks picked, builds with their profile. Without tasks it is the inner engine.</summary>
public class TaskRecommendationEngine : IRecommendationEngine
{
    private readonly IRecommendationEngine _inner;
    private readonly RecommendationEngine _engine;
    private readonly IComponentRepository _repository;
    private readonly RecommendationSettings _settings;
    private readonly TaskSettings _tasks;

    public TaskRecommendationEngine(IRecommendationEngine inner, RecommendationEngine engine, IComponentRepository repository,
        RecommendationSettings settings, TaskSettings tasks)
    {
        _inner = inner;
        _engine = engine;
        _repository = repository;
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
        var result = await _engine.BuildAsync(request, purpose, profile);

        result.Purpose = Purpose.Work;
        result.Tasks = ids;
        result.UnmetTasks = tasks.Where(t => pinned.Any(p => !PartFloors.Passes(p, t.Raise(new PartFloorSettings()))))
            .Select(t => t.Id).ToArray();
        return result;
    }
}
