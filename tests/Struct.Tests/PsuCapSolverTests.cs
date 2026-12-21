using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Models;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class PsuCapSolverTests
{
    public static TheoryData<string> SolverNames() => ["greedy", "greedy+ls", "multistart", "exact"];

    private static IBuildSolver Solver(string name) => name switch
    {
        "greedy" => Engines.Greedy(),
        "greedy+ls" => Engines.GreedyLocalSearch(),
        "multistart" => Engines.MultiStart(),
        _ => Engines.Exact()
    };

    // Required (65 + 50 + 50) * 1.3 = 214.5 W: the 450 W PSU is the cap floor, the 1000 W one is oversized.
    private static BuildProblem Problem()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Single(c => c.Category == Category.Cpu).TechnicalSpecs["TDP"] = "65";
        catalog.Single(c => c.Category == Category.Gpu).TechnicalSpecs["TDP"] = "50";
        catalog.RemoveAll(c => c.Category == Category.Psu);
        catalog.Add(ComponentBuilder.New(Category.Psu, "Corsair CX450").Price(300).Spec("Wattage", "450"));
        catalog.Add(ComponentBuilder.New(Category.Psu, "Corsair RM1000e").Price(700).Spec("Wattage", "1000"));
        return Engines.Problem(catalog, 12000m);
    }

    [Theory]
    [MemberData(nameof(SolverNames))]
    public void FreePsu_IsNotAboveTheCap(string solver)
    {
        var solution = Solver(solver).Solve(Problem());

        Assert.Empty(solution.FailedSlots);
        Assert.Equal("Corsair CX450", solution.Build[Category.Psu]!.Name);
    }

    [Fact]
    public void PsuFloor_IsTheCheapestPsusWattage_NotTheSmallest()
    {
        var problem = Problem();
        var cheap550 = ComponentBuilder.New(Category.Psu, "Corsair CX550").Price(200).Spec("Wattage", "550").Build();
        var candidates = problem.Candidates.ToDictionary(c => c.Key, c => c.Value);
        candidates[Category.Psu] = candidates[Category.Psu].Append(cheap550).ToList();

        Assert.Equal(450, problem.PsuFloorWatts());
        Assert.Equal(550, (problem with { Candidates = candidates }).PsuFloorWatts());
    }

    [Fact]
    public void Exact_TopKOne_StillReachesAFittingPsu()
    {
        var problem = Problem();
        var exact = Engines.Exact(TestConfig.ExactSolver with { TopKPerCategory = 1 });

        var solution = exact.Solve(problem);

        Assert.Empty(solution.FailedSlots);
        Assert.Equal("Corsair CX450", solution.Build[Category.Psu]!.Name);
    }

    [Theory]
    [MemberData(nameof(SolverNames))]
    public void PinnedPsu_IsKept_WithoutTheCap(string solver)
    {
        var problem = Problem();
        var pin = problem.Candidates[Category.Psu].Single(p => p.Name == "Corsair RM1000e");

        var solution = Solver(solver).Solve(problem with { Pinned = [pin] });

        Assert.Empty(solution.FailedSlots);
        Assert.Same(pin, solution.Build[Category.Psu]);
    }

    // Office fills the PSU before the GPU: the CPU-only need is 149.5 W, the full build 539.5 W.
    private static BuildProblem OfficeProblem()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Single(c => c.Category == Category.Cpu).TechnicalSpecs["TDP"] = "65";
        catalog.RemoveAll(c => c.Category is Category.Psu or Category.Gpu);
        catalog.Add(ComponentBuilder.New(Category.Gpu, "NVIDIA RTX 3050").Price(500).Spec("VRAM", "8").Spec("CoreClock", "1500").Spec("TDP", "50").Spec("Length", "240"));
        catalog.Add(ComponentBuilder.New(Category.Gpu, "NVIDIA RTX 4070").Price(2000).Spec("VRAM", "12").Spec("CoreClock", "1920").Spec("TDP", "300").Spec("Length", "240"));
        catalog.Add(ComponentBuilder.New(Category.Psu, "Corsair CX450").Price(300).Spec("Wattage", "450"));
        catalog.Add(ComponentBuilder.New(Category.Psu, "Corsair RM650").Price(500).Spec("Wattage", "650"));
        catalog.Add(ComponentBuilder.New(Category.Psu, "Corsair HX1500").Price(900).Spec("Wattage", "1500"));
        return Engines.Problem(catalog, 12000m, Purpose.Office);
    }

    [Theory]
    [MemberData(nameof(SolverNames))]
    public void Office_PsuBeforeGpu_KeepsTheBestGpu_AndEndsNotOversized(string solver)
    {
        var solution = Solver(solver).Solve(OfficeProblem());

        Assert.Empty(solution.FailedSlots);
        Assert.Equal("NVIDIA RTX 4070", solution.Build[Category.Gpu]!.Name);
        Assert.False(new CompatibilityEngine(TestConfig.Compatibility, TestConfig.Scoring).PsuOversized(solution.Build, 450));
    }

    // Greedy takes the 50 W GPU and the cheapest PSU; the 300 W GPU needs the 650 W PSU too (need 540 W).
    private static BuildProblem GamingLockProblem()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Single(c => c.Category == Category.Cpu).TechnicalSpecs["TDP"] = "65";
        catalog.RemoveAll(c => c.Category is Category.Psu or Category.Gpu);
        catalog.Add(ComponentBuilder.New(Category.Gpu, "NVIDIA RTX 3050").Price(500).Spec("VRAM", "8").Spec("CoreClock", "1500").Spec("TDP", "50").Spec("Length", "240"));
        catalog.Add(ComponentBuilder.New(Category.Gpu, "NVIDIA RTX 4070").Price(3000).Spec("VRAM", "12").Spec("CoreClock", "1920").Spec("TDP", "300").Spec("Length", "240"));
        catalog.Add(ComponentBuilder.New(Category.Psu, "Corsair CX450").Price(300).Spec("Wattage", "450"));
        catalog.Add(ComponentBuilder.New(Category.Psu, "Corsair RM650").Price(500).Spec("Wattage", "650"));
        return Engines.Problem(catalog, LockBudget);
    }

    private const decimal LockBudget = 7750m;

    [Fact]
    public void Gaming_GreedyLs_PairsTheGpuWithAPsu_ToGetPastTheCheapestPsu()
    {
        var solution = Engines.GreedyLocalSearch().Solve(GamingLockProblem());

        Assert.Empty(solution.FailedSlots);
        Assert.Equal("NVIDIA RTX 4070", solution.Build[Category.Gpu]!.Name);
        Assert.Equal("Corsair RM650", solution.Build[Category.Psu]!.Name);
        Assert.False(new CompatibilityEngine(TestConfig.Compatibility, TestConfig.Scoring).PsuOversized(solution.Build, 450));
    }

    [Fact]
    public void Gaming_GreedyLs_WithThePsuPinned_DoesNotUpgradeTheGpuPastIt()
    {
        var problem = GamingLockProblem();
        var pin = problem.Candidates[Category.Psu].Single(p => p.Name == "Corsair CX450");

        var solution = Engines.GreedyLocalSearch().Solve(problem with { Pinned = [pin] });

        Assert.Same(pin, solution.Build[Category.Psu]);
        Assert.Equal("NVIDIA RTX 3050", solution.Build[Category.Gpu]!.Name);
    }

    [Fact]
    public void RightSizePsu_PrefersAFittingPsuNotDearerThanTheOversizedOne()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Single(c => c.Category == Category.Cpu).TechnicalSpecs["TDP"] = "65";
        catalog.Single(c => c.Category == Category.Gpu).TechnicalSpecs["TDP"] = "150";
        catalog.RemoveAll(c => c.Category == Category.Psu);
        catalog.Add(ComponentBuilder.New(Category.Psu, "Corsair RM1000e").Price(300).Spec("Wattage", "1000"));
        catalog.Add(ComponentBuilder.New(Category.Psu, "Corsair RM650e").Price(400).Spec("Wattage", "650"));
        catalog.Add(ComponentBuilder.New(Category.Psu, "Corsair CX550").Price(250).Spec("Wattage", "550"));
        var problem = Engines.Problem(catalog, 20000m);
        var build = new BuildContext();
        foreach (var part in problem.Candidates.Values.Select(c => c.First(p => p.Name != "Corsair CX550" && p.Name != "Corsair RM650e")))
            build.Assign(part);

        Assert.True(Engines.Greedy().RightSizePsu(problem, build));
        Assert.Equal("Corsair CX550", build.Psu!.Name);
    }

    [Theory]
    [InlineData(20000, true)]
    [InlineData(0, false)]
    public void RightSizePsu_FallsBackToADearerFittingPsu_OnlyWhenTheBudgetAllows(int slack, bool swaps)
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Single(c => c.Category == Category.Cpu).TechnicalSpecs["TDP"] = "65";
        catalog.Single(c => c.Category == Category.Gpu).TechnicalSpecs["TDP"] = "150";
        catalog.RemoveAll(c => c.Category == Category.Psu);
        catalog.Add(ComponentBuilder.New(Category.Psu, "Corsair RM1000e").Price(300).Spec("Wattage", "1000"));
        catalog.Add(ComponentBuilder.New(Category.Psu, "Corsair RM650e").Price(400).Spec("Wattage", "650"));
        catalog.Add(ComponentBuilder.New(Category.Psu, "Weak 100").Price(100).Spec("Wattage", "100"));
        var problem = Engines.Problem(catalog, 20000m);
        var build = new BuildContext();
        foreach (var part in problem.Candidates.Values.Select(c => c.First(p => p.Name == "Corsair RM1000e" || p.Category != Category.Psu)))
            build.Assign(part);
        problem = problem with { Budget = build.Components.Sum(c => c.Price) + (slack == 0 ? 0 : 100) };

        Assert.Equal(swaps, Engines.Greedy().RightSizePsu(problem, build));
        Assert.Equal(swaps ? "Corsair RM650e" : "Corsair RM1000e", build.Psu!.Name);
    }
}
