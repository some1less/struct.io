using Struct.BLL.Core.Recommendation.Models;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation.Tasks;

/// <summary>One thing the user does at work. Office is scored by the Office profile and weights, the others by Work's.</summary>
public record WorkTask
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public Purpose ScoredAs { get; init; }

    /// <summary>The GPU's weight; the CPU gets the rest of Work's CPU + GPU. 0 for Office, which keeps its profile's own.</summary>
    public double GpuWeight { get; init; }

    public bool NeedsGpu { get; init; }

    // The vendor's recommended configuration, not its minimum.
    public double MinCpuCores { get; init; }
    public double MinRamGb { get; init; }
    public double MinGpuVramGb { get; init; }

    /// <summary>The vendor pages the minimums come from.</summary>
    public string[] Sources { get; init; } = [];

    public PartFloorSettings Raise(PartFloorSettings floors) => floors with
    {
        MinCpuCores = Math.Max(floors.MinCpuCores, MinCpuCores),
        MinRamCapacityGb = Math.Max(floors.MinRamCapacityGb, MinRamGb),
        MinGpuVramGb = Math.Max(floors.MinGpuVramGb, MinGpuVramGb)
    };
}

public record TaskSettings
{
    public List<WorkTask> All { get; init; } = [];

    public WorkTask Get(string id) => All.First(t => t.Id == id);

    public TaskSettings Validated(RecommendationSettings recommendation)
    {
        InvalidOperationException Bad(string what) => new($"Engine:Tasks {what}");

        var weights = recommendation.Profiles[Purpose.Work].Weights;
        var shared = weights[Category.Cpu] + weights[Category.Gpu];
        if (All.Any(t => t.Id.Length == 0) || All.DistinctBy(t => t.Id).Count() != All.Count) throw Bad("needs unique, non-empty ids.");
        foreach (var task in All)
        {
            if (task.ScoredAs is not (Purpose.Work or Purpose.Office))
                throw Bad($"'{task.Id}' must be scored as Work or Office, not {task.ScoredAs}.");
            if (task.ScoredAs == Purpose.Work && !(task.GpuWeight > 0 && task.GpuWeight < shared))
                throw Bad($"'{task.Id}' needs 0 < GpuWeight < {shared} (Work CPU + GPU), got {task.GpuWeight}.");
            if (task.Sources.Length == 0 && (task.MinCpuCores > 0 || task.MinRamGb > 0 || task.MinGpuVramGb > 0))
                throw Bad($"'{task.Id}' has minimums, so it needs a source.");
        }

        return this;
    }
}
