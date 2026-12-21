using System.Diagnostics;
using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring;
using Struct.BLL.Core.Specs;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.DAL.Models;

namespace Struct.Evaluation;

/// <summary>
/// Runs greedy, greedy + local search, multi-start over it and exact (over all candidates) on budget × purpose scenarios and reports
/// each build against the best one found; plus TopK and λ sweeps. Exact starts from the multi-start build, so the best
/// is the exact build; it is a proven optimum only when exact finished within its time limit (ref_proven).
/// </summary>
public sealed class EvaluationHarness
{
    public const int AllCandidates = int.MaxValue;
    public static readonly decimal[] Budgets = [3000, 4000, 5000, 6000, 8000, 10000, 15000];
    // Named before any solver ran on them, so the grid has cells no design choice was tuned on.
    public static readonly decimal[] HeldOutBudgets = [3500, 6500, 11000];
    // 3000…25000 zł in 125 zł steps: 177 budgets × 3 purposes = 531 cells, and every design and held-out budget is one of them.
    public static readonly decimal[] GridBudgets = Enumerable.Range(0, 177).Select(k => 3000m + 125 * k).ToArray();
    public static readonly int[] TopKs = [10, 20, 40, AllCandidates];
    public static readonly double[] Lambdas = [0, 0.25, 0.5, 1.0];

    private readonly RecommendationSettings _recommendation;
    private readonly ObjectiveSettings _objective;
    private readonly ExactSolverSettings _exact;
    private readonly CompatibilityEngine _compatibility;
    private readonly IBenchmarkProvider _benchmarks;
    // One cache for the objective and every solver, so all of them see identical scores.
    private readonly CachingScorer _scorer;

    public EvaluationHarness(IReadOnlyList<Component> catalog, RecommendationSettings recommendation,
        ObjectiveSettings objective, CompatibilitySettings compatibility, ExactSolverSettings exact,
        IBenchmarkProvider benchmarks, ScoringSettings scoring)
    {
        _scorer = new(new PerformanceScorer(benchmarks, scoring));
        _benchmarks = benchmarks;
        Catalog = catalog.Where(benchmarks.Matches).ToList();
        _recommendation = recommendation;
        _objective = objective;
        _exact = exact;
        _compatibility = new CompatibilityEngine(compatibility, scoring);
    }

    public IReadOnlyList<Component> Catalog { get; }

    public IEnumerable<EvaluationRow> Grid(IEnumerable<decimal> budgets) =>
        Scenarios(budgets).SelectMany(s => CompareSolvers(s.Budget, s.Purpose, _objective).Rows);

    public IEnumerable<EvaluationRow> LambdaSweep(IEnumerable<decimal> budgets) =>
        from s in Scenarios(budgets)
        from lambda in Lambdas
        from row in CompareSolvers(s.Budget, s.Purpose, _objective with { BottleneckWeight = lambda }).Rows
        select row;

    public IEnumerable<EvaluationRow> TopKSweep(IEnumerable<decimal> budgets)
    {
        var objective = new BuildObjective(_scorer, _objective);
        foreach (var (budget, purpose) in Scenarios(budgets))
        {
            var problem = Problem(budget, purpose);
            // No seed: a full-catalog seed would lift every K to the multi-start build and hide what pruning to K loses.
            var runs = TopKs.Select(k => Measure(k, Exact(objective, k, seed: null), problem, objective)).ToList();
            foreach (var row in Rows(runs, problem, _objective.BottleneckWeight)) yield return row;
        }
    }

    /// <summary>Writes every CSV and returns the grid and sanity results, so callers need not parse them back.</summary>
    public (IReadOnlyList<EvaluationRow> Grid, SanityResult Sanity) WriteAll(string outputDir)
    {
        WarmUp();
        Directory.CreateDirectory(outputDir);
        var cells = Scenarios(GridBudgets).Select(s => CompareSolvers(s.Budget, s.Purpose, _objective)).ToList();
        var grid = cells.SelectMany(c => c.Rows).ToList();
        Write(Path.Combine(outputDir, "grid.csv"), grid);
        Write(Path.Combine(outputDir, "topk.csv"), TopKSweep(Budgets));
        Write(Path.Combine(outputDir, "lambda.csv"), LambdaSweep(Budgets));
        var sanity = Sanity(cells);
        var sanityPath = Path.Combine(outputDir, "sanity.csv");
        File.WriteAllLines(sanityPath, sanity.Findings.Select(f => f.ToCsv()).Prepend(Finding.Header));
        Console.WriteLine($"wrote {sanityPath}");
        Console.WriteLine(Plausibility.Summary(sanity));
        return (grid, sanity);
    }

    public SanityResult Sanity(IEnumerable<decimal> budgets) =>
        Sanity(Scenarios(budgets).Select(s => CompareSolvers(s.Budget, s.Purpose, _objective)).ToList());

    private SanityResult Sanity(IReadOnlyList<Cell> cells)
    {
        var psuWatts = Catalog.Where(c => c.Category == Category.Psu)
            .Select(c => SpecReader.GetNumber(c.TechnicalSpecs, Spec.Wattage, 0)).Where(w => w > 0).ToList();
        var findings = new List<Finding>();
        int checkedBuilds = 0, unproven = 0;
        foreach (var purpose in Enum.GetValues<Purpose>())
            foreach (var solverName in Plausibility.Solvers)
            {
                var solved = cells.Where(c => c.Problem.Purpose == purpose)
                    .Select(c => (c.Problem, Run: c.Runs.Single(r => r.Solver == solverName)))
                    .Select(c => (c.Problem, c.Run.Solution, c.Run.Objective)).ToList();
                checkedBuilds += solved.Count;
                bool isExact = solverName == "exact";
                var timedOut = solved.Where(b => b.Solution.TimedOut).Select(b => b.Problem.Budget).ToHashSet();
                if (isExact) unproven += timedOut.Count;
                var perBuild = solved.SelectMany(b =>
                    Plausibility.Check(b.Solution.Build, purpose, b.Problem.Budget, _compatibility, psuWatts,
                            b.Solution.FailedSlots.Count == 0, b.Problem, _scorer)
                        .Select(f => f with { RefProven = isExact ? (!timedOut.Contains(b.Problem.Budget)).ToString().ToLowerInvariant() : "" }));
                var builds = solved.Select(b => (b.Problem.Budget, b.Solution.Build, b.Objective)).ToList();
                findings.AddRange(perBuild.Concat(Plausibility.Monotonic(solverName, purpose, builds, _scorer, isExact ? timedOut : null))
                    .Select(f => f with { Solver = solverName }));
            }
        return new SanityResult(findings.OrderBy(f => f.Solver).ThenBy(f => f.Purpose).ThenBy(f => f.Budget).ToList(), checkedBuilds, unproven);
    }

    // JIT and the score cache, once, so each measured run is the search alone.
    private void WarmUp()
    {
        foreach (var purpose in Enum.GetValues<Purpose>())
            foreach (var solver in Solvers(new BuildObjective(_scorer, _objective), TopKs[0]))
                solver.Solve(Problem(Budgets[0], purpose));
    }

    private static void Write(string path, IEnumerable<EvaluationRow> rows)
    {
        File.WriteAllLines(path, rows.Select(r => r.ToCsv()).Prepend(EvaluationRow.Header));
        Console.WriteLine($"wrote {path}");
    }

    private static IEnumerable<(decimal Budget, Purpose Purpose)> Scenarios(IEnumerable<decimal> budgets) =>
        from budget in budgets from purpose in Enum.GetValues<Purpose>() select (budget, purpose);

    private Cell CompareSolvers(decimal budget, Purpose purpose, ObjectiveSettings settings)
    {
        var objective = new BuildObjective(_scorer, settings);
        var problem = Problem(budget, purpose);
        var runs = Solvers(objective, AllCandidates)
            .Select(s => Measure(s is ExactBuildSolver ? AllCandidates : null, s, problem, objective))
            .ToList();
        return new Cell(problem, runs, Rows(runs, problem, settings.BottleneckWeight).ToList());
    }

    private IBuildSolver[] Solvers(BuildObjective objective, int topK)
    {
        var greedy = new GreedySolver(_compatibility, _scorer, _recommendation);
        var localSearch = new GreedyLocalSearchSolver(greedy, _compatibility, objective);
        var multiStart = new MultiStartSolver(localSearch, objective);
        return [greedy, localSearch, multiStart, Exact(objective, topK, multiStart)];
    }

    // Seeded with the live solver's build: exact then only has to prove it optimal or beat it.
    private ExactBuildSolver Exact(BuildObjective objective, int topK, MultiStartSolver? seed) =>
        new(_compatibility, objective, _scorer, _exact with { TopKPerCategory = topK }, seed);

    private BuildProblem Problem(decimal budget, Purpose purpose)
    {
        var profile = _recommendation.Profiles[purpose];
        var candidates = profile.Sequence.ToDictionary(c => c,
            c => (IReadOnlyList<Component>)Catalog.Where(p => p.Category == c && PartFloors.IsCandidate(p, profile.Floors, _benchmarks)).ToList());
        return new BuildProblem(candidates, profile, purpose, budget);
    }

    private static Run Measure(int? topK, IBuildSolver solver, BuildProblem problem, BuildObjective objective)
    {
        // Heuristics take milliseconds, so one run is noise: their time is the median of 5. Exact runs once.
        var times = new double[solver is ExactBuildSolver ? 1 : 5];
        BuildSolution solution = null!;
        for (int i = 0; i < times.Length; i++)
        {
            var clock = Stopwatch.StartNew();
            solution = solver.Solve(problem);
            times[i] = clock.Elapsed.TotalMilliseconds;
        }
        double ms = times.Order().ElementAt(times.Length / 2);
        string name = solver switch
        {
            GreedySolver => "greedy", GreedyLocalSearchSolver => "greedy+ls", MultiStartSolver => "multistart",
            ExactBuildSolver => "exact", _ => throw new ArgumentException($"Unlabelled solver {solver.GetType().Name}")
        };
        return new Run(name, topK, solution, objective.Evaluate(solution.Build, problem.Profile.Weights, problem.Purpose), ms);
    }

    private IEnumerable<EvaluationRow> Rows(List<Run> runs, BuildProblem problem, double lambda)
    {
        var best = runs.MaxBy(r => (r.Filled, r.Objective))!;
        // Seeded exact is never below another solver, so a full search that finished proves the best build optimal.
        bool proven = runs.Any(r => r.Solver == "exact" && r.TopK == AllCandidates && !r.Solution.TimedOut);
        return runs.Select(run => new EvaluationRow(
            problem.Budget, problem.Purpose, run.Solver, run.TopK, lambda, run.Objective,
            run.Slots.SetEquals(best.Slots) && best.Objective > 0 ? run.Objective / best.Objective * 100 : null,
            run.Solution.TotalPrice, run.Solution.FailedSlots.Count == 0, run.Filled, run.Solution.TimedOut, run.Ms,
            run.Solution.Build.Cpu?.Name ?? "", run.Solution.Build.Gpu?.Name ?? "", proven,
            run.Solution.Build.Cpu is { } cpu ? _scorer.CalculateScore(cpu, problem.Purpose) : null,
            run.Solution.Build.Gpu is { } gpu ? _scorer.CalculateScore(gpu, problem.Purpose) : null));
    }

    private sealed record Cell(BuildProblem Problem, List<Run> Runs, List<EvaluationRow> Rows);

    private sealed record Run(string Solver, int? TopK, BuildSolution Solution, double Objective, double Ms)
    {
        public int Filled => Solution.Build.Components.Count();
        public HashSet<Category> Slots { get; } = Solution.Build.Components.Select(c => c.Category).ToHashSet();
    }
}
