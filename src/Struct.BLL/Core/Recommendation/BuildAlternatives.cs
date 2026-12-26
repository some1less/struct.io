using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Games;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Recommendation.Tasks;
using Struct.BLL.Core.Scoring;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;
using Struct.DAL.Repositories.Interfaces;

namespace Struct.BLL.Core.Recommendation;

/// <summary>For each slot of a build: which parts fit the rest of it, and the nearest ones the recommender would offer.</summary>
public class BuildAlternatives
{
    private const string NoPicture = "No picture: this CPU has no graphics of its own, and the build has no graphics card.";

    /// <summary>The most one extra shown point (of 100) may cost, as a share of the current part's price.</summary>
    private const decimal MaxPricePerPoint = 0.2m;

    private readonly IComponentRepository _repository;
    private readonly ICompatibilityEngine _compatibility;
    private readonly IPerformanceScorer _scorer;
    private readonly IBenchmarkProvider _benchmarks;
    private readonly RecommendationSettings _settings;
    private readonly TaskSettings _tasks;
    private readonly GameCatalog _games;

    public BuildAlternatives(IComponentRepository repository, ICompatibilityEngine compatibility, IPerformanceScorer scorer,
        IBenchmarkProvider benchmarks, RecommendationSettings settings, TaskSettings tasks, GameCatalog games)
    {
        _repository = repository;
        _compatibility = compatibility;
        _scorer = scorer;
        _benchmarks = benchmarks;
        _settings = settings;
        _tasks = tasks;
        _games = games;
    }

    /// <summary>The ids of games and tasks must exist.</summary>
    public async Task<IReadOnlyList<SlotAlternatives>> ForAsync(AlternativesRequest request)
    {
        var current = await PinnedParts.LoadAsync(_repository, _compatibility, request.ComponentIds);
        var tasks = request.Tasks.Distinct().Select(_tasks.Get).ToList();
        var (purpose, profile) = tasks.Count > 0
            ? TaskProfile.Compose(_settings, tasks, current)
            : (request.Purpose, _settings.Profiles[request.Purpose]);

        var parts = await PricedPartsAsync();
        var build = new BuildContext();
        foreach (var part in current) build.Assign(part);
        var total = current.Sum(p => p.Price);
        var offered = Offered(parts, build, profile, purpose, request.Games);

        return Enum.GetValues<Category>().Where(c => BuildContext.SlotOf(c) == c).Select(slot => new SlotAlternatives(
            slot.ToString(),
            profile.Sequence.Contains(slot) ? Nearest(offered.Where(p => p.Category == slot), build[slot], purpose) : [],
            parts.Where(p => BuildContext.SlotOf(p.Category) == slot).OrderBy(p => p.Price).ThenBy(p => p.Id)
                .Select(p => Row(p, build, profile, purpose, total)).ToList())).ToList();
    }

    private async Task<List<Component>> PricedPartsAsync()
    {
        var parts = new List<Component>();
        foreach (var category in Enum.GetValues<Category>())
            parts.AddRange((await _repository.GetByCategoryAsync(category, 1, 5000)).Where(p => p.Price > 0));
        return parts;
    }

    // Assigning replaces the part in the slot, so one context of the whole build serves every slot.
    private PartAlternative Row(Component part, BuildContext build, PurposeProfile profile, Purpose purpose, decimal total)
    {
        var conflicts = _compatibility.CheckCompatibility(build, part).Conflicts;
        // The profile asks for CPU graphics when the tasks need no card, the build has none and its own CPU has graphics.
        if (profile.Floors.RequireCpuGraphics && part.Category == Category.Cpu && !CpuGraphics.Has(part))
            conflicts.Add(new(ViolationCode.NoGraphics, [Category.Cpu, Category.Gpu], NoPicture));

        var trial = build.Clone();
        trial.Assign(part);

        return new PartAlternative(part.Id, conflicts.Count == 0,
            conflicts.Select(c => c.Text).ToList(),
            conflicts.Select(c => new PartConflict(c.Code, c.Slots.Select(s => s.ToString()).ToList(), c.Needs, c.Has)).ToList(),
            _compatibility.Power(trial) is { } power ? Math.Ceiling(power.RequiredWatts) : null,
            Shown(part, purpose), _scorer.SourceOf(part),
            total - (build[part.Category]?.Price ?? 0) + part.Price);
    }

    /// <summary>The parts the recommender itself could put into this build.</summary>
    private List<Component> Offered(List<Component> parts, BuildContext build, PurposeProfile profile, Purpose purpose, string[] gameIds)
    {
        var candidates = parts.Where(p => PartFloors.IsCandidate(p, profile.Floors, _benchmarks)).ToList();
        var psus = new Dictionary<Category, IReadOnlyList<Component>>
        {
            [Category.Psu] = candidates.Where(p => p.Category == Category.Psu).ToList()
        };
        var psuFloor = new BuildProblem(psus, profile, purpose, 0).PsuFloorWatts();
        var games = gameIds.Distinct().Select(_games.Get).ToList();

        return candidates.Where(p => games.All(g => GameMinimums.Meets(p, g, _benchmarks))
                                     && _compatibility.Fits(build, p, psuFloor)).ToList();
    }

    private List<int> Nearest(IEnumerable<Component> pool, Component? current, Purpose purpose)
    {
        var steps = Steps(pool, purpose);
        if (current == null) return steps.Take(2).Select(p => p.Id).ToList();

        var worth = steps.Where(p => IsWorthIt(p, current, purpose)).ToList();
        var cheaper = worth.Where(p => p.Price < current.Price).TakeLast(2);
        var dearer = worth.Where(p => p.Price >= current.Price && Measure(p, purpose) > Measure(current, purpose)).Take(2);
        return cheaper.Concat(dearer).Select(p => p.Id).ToList();
    }

    /// <summary>
    /// A cheaper part gives at least as many points per złoty as the current one; a dearer one stays within
    /// <see cref="MaxPricePerPoint"/>. Not for a PSU, which has no score.
    /// </summary>
    private bool IsWorthIt(Component part, Component current, Purpose purpose)
    {
        if (part.Category == Category.Psu) return true;
        // decimal, so that an exact tie is not lost to binary rounding
        var (points, nowPoints) = ((decimal)Shown(part, purpose) * 100, (decimal)Shown(current, purpose) * 100);
        return part.Price < current.Price
            ? points * current.Price >= nowPoints * part.Price
            : part.Price - current.Price <= MaxPricePerPoint * current.Price * (points - nowPoints);
    }

    /// <summary>The parts that measure more than every cheaper one, so equal parts appear once, as the cheapest.</summary>
    private List<Component> Steps(IEnumerable<Component> pool, Purpose purpose)
    {
        var steps = new List<Component>();
        var best = -1.0;
        foreach (var part in pool.OrderBy(p => p.Price).ThenByDescending(p => Measure(p, purpose)).ThenBy(p => p.Id))
        {
            var measure = Measure(part, purpose);
            if (measure <= best) continue;
            steps.Add(part);
            best = measure;
        }

        return steps;
    }

    /// <summary>Watts for a PSU, which has no score; else the whole points the page shows.</summary>
    private double Measure(Component part, Purpose purpose) => part.Category == Category.Psu
        ? SpecReader.GetNumber(part.TechnicalSpecs, Spec.Wattage, 0)
        : Math.Round(Shown(part, purpose) * 100, MidpointRounding.AwayFromZero);

    private double Shown(Component part, Purpose purpose) =>
        Math.Round(PerformanceScorer.Display(_scorer.CalculateScore(part, purpose)), 3);
}
