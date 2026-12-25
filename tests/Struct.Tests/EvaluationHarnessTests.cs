using System.Globalization;
using Struct.BLL.Core;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;
using Struct.Evaluation;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class EvaluationHarnessTests
{
    private static EvaluationHarness Harness(List<Component> catalog) =>
        new(catalog, TestConfig.Recommendation, TestConfig.Objective, TestConfig.Compatibility, TestConfig.ExactSolver, new TestBenchmarks(), TestConfig.Scoring, TestConfig.Tasks);

    [Fact]
    public void Grid_RunsEverySolverPerPurpose_AgainstTheExactOptimum()
    {
        var rows = Harness(CatalogFactory.UpgradableCatalog()).Grid([9000m]).ToList();

        Assert.Equal(8, rows.Count);
        Assert.All(rows, r => Assert.True(r.CpuScore > 0 && r.GpuScore != null));
        var gaming = rows.Where(r => r.Purpose == Purpose.Gaming).ToDictionary(r => r.Solver);
        Assert.Equal(100, gaming["exact"].PctOfOptimal!.Value, precision: 9);
        Assert.All(gaming.Values, r => Assert.True(r.RefProven));
        Assert.Contains("4060", gaming["greedy"].Gpu);
        // Catalog parts all come with Id 0; the upgrade pass must still tell them apart.
        Assert.Contains("4090", gaming["greedy+ls"].Gpu);
        Assert.True(gaming["greedy"].PctOfOptimal < gaming["greedy+ls"].PctOfOptimal);
        Assert.True(gaming["greedy+ls"].PctOfOptimal <= gaming["multistart"].PctOfOptimal);
        Assert.All(gaming.Values, r => Assert.True(r.Complete && r.Price <= 9000m && r.Ms >= 0));
    }

    [Fact]
    public void Grid_NothingAffordable_LeavesPctEmpty()
    {
        var row = Harness(CatalogFactory.FullCoherentCatalog()).Grid([100m]).First();

        Assert.False(row.Complete);
        Assert.Null(row.PctOfOptimal);
        Assert.Equal("", row.Cpu);
    }

    [Fact]
    public void Grid_RunWithFewerSlotsThanTheBest_GetsNoPct()
    {
        // The catalog costs 7250 in total; at 7300 greedy's slot budgets strand money and leave one slot empty.
        var rows = Harness(CatalogFactory.FullCoherentCatalog()).Grid([7300m])
            .Where(r => r.Purpose == Purpose.Gaming).ToDictionary(r => r.Solver);

        Assert.Equal(7, rows["greedy"].Filled);
        Assert.Null(rows["greedy"].PctOfOptimal);
        Assert.Equal(8, rows["exact"].Filled);
        Assert.Equal(100, rows["exact"].PctOfOptimal!.Value, precision: 9);
    }

    [Fact]
    public void Grid_ExactPastItsTimeLimit_LeavesTheReferenceUnproven()
    {
        var harness = new EvaluationHarness(CatalogFactory.UpgradableCatalog(), TestConfig.Recommendation,
            TestConfig.Objective, TestConfig.Compatibility, TestConfig.ExactSolver with { TimeLimit = TimeSpan.Zero }, new TestBenchmarks(), TestConfig.Scoring, TestConfig.Tasks);

        var rows = harness.Grid([9000m]).ToList();

        Assert.All(rows.Where(r => r.Solver == "exact"), r => Assert.True(r.TimedOut));
        Assert.All(rows, r => Assert.False(r.RefProven));
    }

    [Fact]
    public void Sweeps_CoverEveryTopKAndLambda()
    {
        var harness = Harness(CatalogFactory.GreedyTrapCatalog());

        var topK = harness.TopKSweep([9000m]).ToList();
        var lambda = harness.LambdaSweep([9000m]).ToList();

        Assert.Equal(EvaluationHarness.TopKs.Length * 2, topK.Count);
        Assert.All(topK, r => Assert.Equal("exact", r.Solver));
        Assert.Equal(EvaluationHarness.TopKs, topK.Where(r => r.Purpose == Purpose.Gaming).Select(r => r.TopK!.Value));
        Assert.Equal(EvaluationHarness.Lambdas.Length * 2 * 4, lambda.Count);
        Assert.Equal(EvaluationHarness.Lambdas, lambda.Select(r => r.Lambda).Distinct());
    }

    [Fact]
    public void Csv_QuotesNames_AndLabelsTheUnboundedTopK()
    {
        var row = new EvaluationRow(5000m, Purpose.Work, "exact", EvaluationHarness.AllCandidates, 0.5,
            1.23456, 99.5, 4500m, true, 8, false, 1.5, "Ryzen \"X\", 8C", "", true, 0.5, null);

        Assert.Equal("5000,Work,exact,all,0.5,1.2346,99.50,4500,90.00,true,8,false,1.50,\"Ryzen \"\"X\"\", 8C\",\"\",true,0.5000,",
            row.ToCsv());
    }

    [Fact]
    public void CiFixture_GivesTheLiveSolverAFullBuild_AtTheSmokeAndE2eBudgets()
    {
        // smoke.sh asks for 5000 and 12000 zł per purpose; the e2e test opens Gaming at 9000 zł
        var harness = EvaluationSetup.FromRepo(LocalCatalogFactAttribute.RepoRoot(), CiFixture, CiBenchmarks);

        var live = harness.Grid([5000m, 9000m, 12000m]).Where(r => r.Solver == "multistart").ToList();

        Assert.Equal(2 * 3, live.Count);
        Assert.All(live, r => Assert.True(r.Complete, $"{r.Purpose} @ {r.Budget}: {r.Filled} slots"));
    }

    [LocalCatalogFact]
    public void RealCatalog_Gaming4000_BeatsTheIssue35Target()
    {
        var harness = EvaluationSetup.FromRepo(LocalCatalogFactAttribute.RepoRoot(), "data/clean_database.json");

        var live = harness.Grid([4000m]).Single(r => r.Purpose == Purpose.Gaming && r.Solver == "multistart");

        Assert.True(live.PctOfOptimal >= 99, $"{live.PctOfOptimal}% of optimal");
    }

    private const string CiFixture = "tests/fixtures/clean_database.json";
    private const string CiBenchmarks = "tests/fixtures/benchmarks";

    [Fact]
    public void FromRepo_LoadsTheCiFixture_ThroughTheSeederPipeline()
    {
        var catalog = EvaluationSetup.FromRepo(LocalCatalogFactAttribute.RepoRoot(), CiFixture, CiBenchmarks).Catalog;

        Assert.Equal(Enum.GetValues<Category>().Length, catalog.Select(c => c.Category).Distinct().Count());
        // A part with no mark is never a candidate, so this fails when the fixture tables lag behind the catalog.
        var benchmarks = BenchmarkScores.FromDirectory(Path.Combine(LocalCatalogFactAttribute.RepoRoot(), CiBenchmarks));
        Assert.All(catalog, part => Assert.True(benchmarks.Matches(part), part.Name));
        Assert.Equal(4, catalog.Count(c => c.Category == Category.Cpu));
        Assert.Equal(5, catalog.Count(c => c.Category == Category.Gpu));
    }

    [Fact]
    public void WriteAll_WritesGridAndBothSweeps()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;

        Harness(CatalogFactory.FullCoherentCatalog()).WriteAll(dir);

        foreach (var file in new[] { "grid.csv", "topk.csv", "lambda.csv" })
            Assert.Equal(EvaluationRow.Header, File.ReadLines(Path.Combine(dir, file)).First());
        Assert.Equal(Finding.Header, File.ReadLines(Path.Combine(dir, "sanity.csv")).First());
        Assert.Equal("task," + EvaluationRow.Header, File.ReadLines(Path.Combine(dir, "tasks.csv")).First());
        // Plain Work at the multiples of 500, the grid's own rows, to compare each task with.
        var work = File.ReadLines(Path.Combine(dir, "grid.csv")).Skip(1).Select(l => l.Split(','))
            .Where(f => f[1] == "Work" && decimal.Parse(f[0], CultureInfo.InvariantCulture) % 500 == 0)
            .Select(f => "work," + string.Join(',', f)).ToList();
        Assert.Equal(45 * 4, work.Count);
        Assert.Equal(work, File.ReadLines(Path.Combine(dir, "tasks.csv")).Where(l => l.StartsWith("work,", StringComparison.Ordinal)));
    }

    [Fact]
    public void TaskGrid_StartsAtEachTasksMinimumBudget_ThenStepsOnMultiplesOf500()
    {
        // 4900 without a card, 6100 with the cheap one.
        var rows = Harness(CatalogFactory.UpgradableCatalog()).TaskGrid(maxBudget: 6600).ToList();

        Assert.Equal(
            [("office", 4900m), ("office", 5000m), ("office", 5500m), ("office", 6000m), ("office", 6500m),
             ("programming", 4900m), ("programming", 5000m), ("programming", 5500m), ("programming", 6000m), ("programming", 6500m),
             ("photo-video", 6100m), ("photo-video", 6500m), ("3d", 6100m), ("3d", 6500m)],
            rows.Where(r => r.Row.Solver == "multistart").Select(r => (r.Task, r.Row.Budget)));
        Assert.Equal(4 * 14, rows.Count);
        Assert.All(rows.Where(r => r.Row.Solver == "multistart"), r => Assert.True(r.Row.Complete, $"{r.Task} @ {r.Row.Budget}"));
    }
}
