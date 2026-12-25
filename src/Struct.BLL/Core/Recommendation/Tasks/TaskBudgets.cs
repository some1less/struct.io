using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.DAL.Repositories.Interfaces;

namespace Struct.BLL.Core.Recommendation.Tasks;

public record TaskBudget(
    string Id, string Name, decimal MinBudget, bool NeedsGpu, double MinCpuCores, double MinRamGb, double MinGpuVramGb);

/// <summary>The lowest budget of each task, computed once.</summary>
public class TaskBudgets
{
    public IReadOnlyList<TaskBudget> Tasks { get; private set; } = [];

    /// <returns>Ids of the tasks no build satisfies; they are left out of <see cref="Tasks"/>.</returns>
    public async Task<IReadOnlyList<string>> ComputeAsync(TaskSettings settings, IComponentRepository repository,
        ICompatibilityEngine compatibility, IBenchmarkProvider benchmarks, RecommendationSettings recommendation)
    {
        var tasks = new List<TaskBudget>();
        var leftOut = new List<string>();
        foreach (var task in settings.All)
        {
            var (_, profile) = TaskProfile.Compose(recommendation, [task], []);
            var candidates = await CheapestBuild.CandidatesAsync(repository, profile, benchmarks);
            if (CheapestBuild.MinBudget(candidates, profile, compatibility, recommendation) is { } min)
                tasks.Add(new TaskBudget(task.Id, task.Name, min,
                    task.NeedsGpu, task.MinCpuCores, task.MinRamGb, task.MinGpuVramGb));
            else
                leftOut.Add(task.Id);
        }

        Tasks = tasks;
        return leftOut;
    }
}
