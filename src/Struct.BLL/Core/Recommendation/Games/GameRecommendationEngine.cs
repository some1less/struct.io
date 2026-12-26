using System.Diagnostics;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;
using Struct.DAL.Repositories.Interfaces;

namespace Struct.BLL.Core.Recommendation.Games;

/// <summary>
/// With games picked, builds once more with their minimums and CPU/GPU weights and shows that build only when it
/// is really better than today's. Without games it is the inner engine.
/// </summary>
public class GameRecommendationEngine : IRecommendationEngine
{
    private readonly IRecommendationEngine _today;
    private readonly IComponentRepository _repository;
    private readonly ICompatibilityEngine _compatibility;
    private readonly IPerformanceScorer _scorer;
    private readonly IBenchmarkProvider _benchmarks;
    private readonly BuildObjective _objective;
    private readonly IBuildSolver _seed;
    private readonly RecommendationSettings _settings;
    private readonly GameSettings _gameSettings;
    private readonly GameCatalog _catalog;

    public GameRecommendationEngine(IRecommendationEngine today, IComponentRepository repository, ICompatibilityEngine compatibility,
        IPerformanceScorer scorer, IBenchmarkProvider benchmarks, BuildObjective objective, IBuildSolver seed,
        RecommendationSettings settings, GameSettings gameSettings, GameCatalog catalog)
    {
        _today = today;
        _repository = repository;
        _compatibility = compatibility;
        _scorer = scorer;
        _benchmarks = benchmarks;
        _objective = objective;
        _seed = seed;
        _settings = settings;
        _gameSettings = gameSettings;
        _catalog = catalog;
    }

    public async Task<RecommendationResult> GenerateRecommendationAsync(RecommendationRequest request)
    {
        var today = await _today.GenerateRecommendationAsync(request);
        if (request.Games.Length == 0) return today;

        var ids = request.Games.Distinct().ToArray();
        var games = ids.Select(_catalog.Get).ToList();
        var todayParts = await PartsAsync(today);

        var ramFloor = todayParts.Where(p => p.Part.Category == Category.Ram).Select(p => Gb(p.Part)).FirstOrDefault();
        bool KeepsRam(Component part) => part.Category != Category.Ram || Gb(part) >= ramFloor;

        var profile = _settings.Profiles[Purpose.Gaming];
        var settings = _settings with
        {
            Profiles = new Dictionary<Purpose, PurposeProfile>(_settings.Profiles)
            {
                [Purpose.Gaming] = profile with { Weights = GameSteering.Weights(profile.Weights, games, _gameSettings) }
            }
        };
        // Both runs share the time limit; with none left the solver returns its seed's build.
        var clock = Stopwatch.StartNew();
        Task<RecommendationResult> Build(Func<Component, bool> allowed)
        {
            var left = _gameSettings.SolverTimeLimit - clock.Elapsed;
            var solver = new ExactBuildSolver(_compatibility, _objective, _scorer, new ExactSolverSettings
            {
                TopKPerCategory = int.MaxValue,
                TimeLimit = left > TimeSpan.Zero ? left : TimeSpan.Zero
            }, _seed);
            return new RecommendationEngine(GameMinimums.Only(_repository, allowed), _compatibility, solver, _scorer, _benchmarks, settings)
                .GenerateRecommendationAsync(request);
        }

        var steered = await Build(part => KeepsRam(part) && games.All(g => GameMinimums.Meets(part, g, _benchmarks)));
        // The inner engine's number does not know the games; this run's does.
        var withGames = steered.MinBudget;
        if (!steered.IsSuccess) steered = await Build(KeepsRam);
        var steeredParts = await PartsAsync(steered);

        var useSteered = steered.IsSuccess && (!today.IsSuccess || Better(steeredParts, todayParts, games));
        var (shown, parts) = useSteered ? (steered, steeredParts) : (today, todayParts);

        if (!shown.IsSuccess) shown.MinBudget = withGames ?? shown.MinBudget;
        shown.Games = ids;
        var empty = profile.Sequence.Where(c => parts.All(p => BuildContext.SlotOf(p.Part.Category) != c)).ToList();
        var missed = Unmet(parts.Select(p => p.Part), games).ToList();
        shown.UnmetGames = games.Where(g => missed.Contains(g) || empty.Any(c => GameMinimums.Requires(c, g))).Select(g => g.Id).ToArray();
        return shown;
    }

    // Both builds are complete here.
    private bool Better(List<(Component Part, bool IsPinned)> steered, List<(Component Part, bool IsPinned)> today, List<Game> games)
    {
        int Missed(List<(Component Part, bool IsPinned)> build) => Unmet(build.Where(p => !p.IsPinned).Select(p => p.Part), games).Count();
        double Score(List<(Component Part, bool IsPinned)> build, Category category) =>
            _scorer.CalculateScore(build.First(p => p.Part.Category == category).Part, Purpose.Gaming);

        var (missed, missedToday) = (Missed(steered), Missed(today));
        return missed < missedToday
               || (missed == missedToday
                   && (Score(steered, Category.Cpu) > Score(today, Category.Cpu) || Score(steered, Category.Gpu) > Score(today, Category.Gpu)));
    }

    private IEnumerable<Game> Unmet(IEnumerable<Component> parts, List<Game> games) =>
        games.Where(g => !parts.All(p => GameMinimums.Meets(p, g, _benchmarks)));

    private async Task<List<(Component Part, bool IsPinned)>> PartsAsync(RecommendationResult result)
    {
        var parts = new List<(Component, bool)>();
        foreach (var slot in result.Slots)
            parts.Add(((await _repository.GetByIdAsync(slot.Recommendations[0].Component.Id))!, slot.IsPinned));
        return parts;
    }

    private static double Gb(Component ram) => SpecReader.GetNumber(ram.TechnicalSpecs, Spec.Capacity, 0);
}
