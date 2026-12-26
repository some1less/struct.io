using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation.Models;

/// <summary>One recommendation instance: candidate parts for every category in the profile's sequence.
/// <see cref="Pinned"/> parts are fixed by the user: solvers start from them and only fill the other slots.</summary>
public record BuildProblem(
    IReadOnlyDictionary<Category, IReadOnlyList<Component>> Candidates,
    PurposeProfile Profile,
    Purpose Purpose,
    decimal Budget)
{
    public IReadOnlyList<Component> Pinned { get; init; } = [];

    /// <summary>Slots greedy limits only by the remaining total, not by their slot budget.</summary>
    public IReadOnlyList<Category> UncappedSlots { get; init; } = [];

    /// <summary>Each slot's candidates, cheapest first.</summary>
    public Dictionary<Category, List<Component>> CheapestFirst() =>
        Profile.Sequence.ToDictionary(slot => slot, slot => Candidates[slot].OrderBy(p => p.Price).ToList());

    public BuildContext StartBuild()
    {
        var build = new BuildContext();
        foreach (var part in Pinned) build.Assign(part);
        return build;
    }

    // Through BuildContext's slot map, so a pinned HDD pins the SSD slot.
    public bool IsPinned(Category category) =>
        Pinned.Any(p => BuildContext.SlotOf(p.Category) == BuildContext.SlotOf(category));

    /// <summary>Wattage of the cheapest PSU on offer (ties: the smaller wattage), the floor of the oversize cap so it never
    /// forbids the cheapest PSU; null (no cap) when the user pinned the PSU.</summary>
    public double? PsuFloorWatts() => IsPinned(Category.Psu)
        ? null
        : Candidates.GetValueOrDefault(Category.Psu)?
            .Select(p => (p.Price, Watts: SpecReader.GetNumber(p.TechnicalSpecs, Spec.Wattage, 0))).Where(p => p.Watts > 0)
            .OrderBy(p => p.Price).ThenBy(p => p.Watts).Select(p => p.Watts).FirstOrDefault() ?? 0;

    /// <summary>Slot budgets by weight. Pinned slots get their price; the rest of the budget goes to the free slots.</summary>
    public Dictionary<Category, decimal> NominalBudgets()
    {
        var weights = Profile.Weights;
        if (Pinned.Count == 0) return weights.ToDictionary(w => w.Key, w => Budget * (decimal)w.Value);

        var start = StartBuild();
        decimal free = Budget - Pinned.Sum(p => p.Price);
        double freeWeight = weights.Where(w => !IsPinned(w.Key)).Sum(w => w.Value);
        return weights.ToDictionary(w => w.Key,
            w => start[w.Key]?.Price ?? (freeWeight <= 0 ? 0 : free * (decimal)(w.Value / freeWeight)));
    }
}
