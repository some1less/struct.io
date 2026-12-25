using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation.Tasks;

public static class TaskProfile
{
    /// <summary>The purpose that scores the build and the profile that shapes it, for at least one picked task.
    /// The shared settings stay as they are.</summary>
    public static (Purpose Purpose, PurposeProfile Profile) Compose(RecommendationSettings settings,
        IReadOnlyCollection<WorkTask> tasks, IReadOnlyCollection<Component> pinned)
    {
        // Office adds nothing to a Work task.
        var work = tasks.Where(t => t.ScoredAs == Purpose.Work).ToList();
        var purpose = work.Count > 0 ? Purpose.Work : Purpose.Office;
        var picked = work.Count > 0 ? work : tasks;
        var profile = settings.Profiles[purpose];

        var sequence = profile.Sequence;
        var weights = new Dictionary<Category, double>(profile.Weights);
        if (work.Count > 0)
        {
            var gpu = work.Average(t => t.GpuWeight);
            weights[Category.Cpu] += weights[Category.Gpu] - gpu;
            weights[Category.Gpu] = gpu;
        }

        var floors = picked.Aggregate(profile.Floors, (raised, task) => task.Raise(raised));

        // shortcut: a pinned board whose CPUs all lack graphics gets no card slot, so the build stays incomplete;
        // keep the slot for it once the catalog has such boards (sTR5, sWRX8).
        var needsCard = picked.Any(t => t.NeedsGpu)
                        || pinned.Any(p => p.Category == Category.Gpu || (p.Category == Category.Cpu && !CpuGraphics.Has(p)));
        if (!needsCard)
        {
            var rest = 1 - weights[Category.Gpu];
            weights.Remove(Category.Gpu);
            weights = weights.ToDictionary(w => w.Key, w => w.Value / rest);
            sequence = sequence.Where(c => c != Category.Gpu).ToList();
            floors = floors with { RequireCpuGraphics = true };
        }

        return (purpose, profile with { Sequence = sequence, Weights = weights, Floors = floors });
    }
}
