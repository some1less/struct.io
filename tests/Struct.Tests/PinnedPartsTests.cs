using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Models;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class PinnedPartsTests
{
    public static TheoryData<string> SolverNames() => ["greedy", "greedy+ls", "multistart", "exact"];

    private static IBuildSolver Solver(string name) => name switch
    {
        "greedy" => Engines.Greedy(),
        "greedy+ls" => Engines.GreedyLocalSearch(),
        "multistart" => Engines.MultiStart(),
        _ => Engines.Exact()
    };

    private static BuildProblem WithPins(decimal budget, params Func<List<Component>, Component>[] picks)
    {
        var problem = Engines.Problem(CatalogFactory.GreedyTrapCatalog(), budget);
        var all = problem.Candidates.Values.SelectMany(v => v).ToList();
        return problem with { Pinned = picks.Select(p => p(all)).ToList() };
    }

    private static Func<List<Component>, Component> Named(string name) => all => all.Single(c => c.Name == name);

    private static void AssertPinnedKept(BuildProblem problem, BuildSolution solution)
    {
        foreach (var pin in problem.Pinned)
            Assert.Same(pin, solution.Build[pin.Category]);
        Assert.True(solution.TotalPrice <= problem.Budget);
        Assert.Empty(solution.FailedSlots);
        Assert.Equal(8, solution.Build.Components.Count());
        var compat = new CompatibilityEngine(TestConfig.Compatibility, TestConfig.Scoring);
        Assert.All(solution.Build.Components, c => Assert.True(compat.CheckCompatibility(solution.Build, c).IsCompatible));
    }

    [Theory]
    [MemberData(nameof(SolverNames))]
    public void PinnedGpu_PricierThanItsSlotBudget_StaysInTheBuild(string solver)
    {
        // 0.35 × 12000 = 4200 < 5200: only the pin can put the 4090 in.
        var problem = WithPins(12000m, Named("NVIDIA RTX 4090"));

        AssertPinnedKept(problem, Solver(solver).Solve(problem));
    }

    [Theory]
    [MemberData(nameof(SolverNames))]
    public void PinnedCpuAndGpu_StayInTheBuild(string solver)
    {
        var problem = WithPins(11000m, Named("NVIDIA RTX 4070"), Named("AMD Ryzen 5 budget"));

        AssertPinnedKept(problem, Solver(solver).Solve(problem));
    }

    [Theory]
    [MemberData(nameof(SolverNames))]
    public void PinnedHdd_TakesTheSsdSlot(string solver)
    {
        var problem = Engines.Problem(CatalogFactory.GreedyTrapCatalog(), 9000m);
        var hdd = ComponentBuilder.New(Category.Hdd, "Seagate Barracuda 2TB").Price(300).Spec("Capacity", "2 TB").Build();
        hdd.Id = 1000;
        problem = problem with { Pinned = [hdd] };

        var solution = Solver(solver).Solve(problem);

        Assert.Same(hdd, solution.Build[Category.Ssd]);
        Assert.Equal(8, solution.Build.Components.Count());
        Assert.Empty(solution.FailedSlots);
        Assert.True(solution.TotalPrice <= problem.Budget);
    }

    [Fact]
    public void Exact_WithPins_IsNeverWorseThanGreedy()
    {
        var problem = WithPins(9000m, Named("NVIDIA RTX 4070"));
        var objective = Engines.Objective();

        var greedy = Engines.Greedy().Solve(problem);
        var exact = Engines.Exact().Solve(problem);

        Assert.Same(problem.Pinned[0], exact.Build.Gpu);
        Assert.True(objective.Evaluate(exact.Build, problem.Profile.Weights, problem.Purpose)
                    >= objective.Evaluate(greedy.Build, problem.Profile.Weights, problem.Purpose));
    }

    [Fact]
    public void Exact_WithASeed_AndPins_KeepsThePins()
    {
        // The pinned CPU is the weaker one, so a seed solved without the pin would score higher and win.
        var problem = WithPins(12000m, Named("AMD Ryzen 5 budget"));

        var solution = Engines.Exact(seed: Engines.MultiStart()).Solve(problem);

        AssertPinnedKept(problem, solution);
    }

    [Fact]
    public void Greedy_SplitsTheRestOfTheBudgetByWeightOverFreeSlotsOnly()
    {
        var problem = WithPins(12000m, Named("NVIDIA RTX 4090"));

        var budgets = problem.NominalBudgets();

        Assert.Equal(5200m, budgets[Category.Gpu]);
        Assert.Equal(12000m - 5200m, budgets.Where(b => b.Key != Category.Gpu).Sum(b => b.Value), precision: 6);
    }
}
