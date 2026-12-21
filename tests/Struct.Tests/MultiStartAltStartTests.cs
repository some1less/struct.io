using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Models;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class MultiStartAltStartTests
{
    private static BuildProblem WithProfile(BuildProblem problem, Func<PurposeProfile, PurposeProfile> change) =>
        problem with { Profile = change(problem.Profile) };

    // Budget 9000: the GPU slot is 3150 zł, so 1.1 allows 3465; the 4090 costs 4000.
    [Fact]
    public void UncappedSlot_LetsGreedyTakeAGpuAboveTheDefaultCap()
    {
        var problem = Engines.Problem(CatalogFactory.UpgradableCatalog(), 9000m);
        var uncapped = problem with { UncappedSlots = [Category.Gpu] };

        Assert.Equal("NVIDIA RTX 4060", Engines.Greedy().Solve(problem).Build.Gpu!.Name);
        Assert.Equal("NVIDIA RTX 4090", Engines.Greedy().Solve(uncapped).Build.Gpu!.Name);
    }

    // Budget 9000 leaves 3300 after the greedy build, so the 4400 GPU is +3400 and no single move buys it, and a CPU
    // downgrade alone lowers the objective. The strong GPU needs the 650 W PSU, so the trade changes three slots.
    private static (BuildProblem Problem, FixedScorer Scorer) CpuHeavyProblem()
    {
        var catalog = CatalogFactory.FullCoherentCatalog()
            .Where(c => c.Category is not (Category.Cpu or Category.Gpu or Category.Psu)).ToList();
        catalog.AddRange([
            Cpu("CPU mid", 2000), Cpu("CPU cheap", 600),
            Gpu("GPU weak", 1000, 50), Gpu("GPU strong", 4400, 300),
            ComponentBuilder.New(Category.Psu, "PSU 450").Price(300).Spec("Wattage", "450"),
            ComponentBuilder.New(Category.Psu, "PSU 650").Price(400).Spec("Wattage", "650")
        ]);
        var scores = catalog.ToDictionary(c => c.Name, _ => 0.5);
        scores["CPU mid"] = 0.6; scores["CPU cheap"] = 0.4;
        scores["GPU weak"] = 0.35; scores["GPU strong"] = 1.0;
        var problem = Engines.Problem(catalog, 9000m);
        return (WithProfile(problem, p => p with { AltStartUncappedSlots = new() }), new FixedScorer(scores));

        static Component Cpu(string name, decimal price) => ComponentBuilder.New(Category.Cpu, name).Price(price)
            .Spec("Socket", "AM5").Spec("MemoryType", "DDR5").Spec("TDP", "65");

        static Component Gpu(string name, decimal price, int tdp) => ComponentBuilder.New(Category.Gpu, name).Price(price)
            .Spec("TDP", tdp.ToString()).Spec("Length", "240");
    }

    [Fact]
    public void AltStart_BeatsTheDefaultStarts_WhenItsGpuIsUncapped()
    {
        var (problem, scorer) = CpuHeavyProblem();
        var objective = new BuildObjective(scorer, TestConfig.Objective);
        var alt = WithProfile(problem, p => p with { AltStartUncappedSlots = [Category.Gpu] });

        var today = Engines.MultiStart(scorer).Solve(problem);
        var withAlt = Engines.MultiStart(scorer).Solve(alt);

        Assert.Equal("GPU weak", today.Build.Gpu!.Name);
        Assert.Equal("GPU strong", withAlt.Build.Gpu!.Name);
        Assert.True(objective.Evaluate(withAlt.Build, problem.Profile.Weights, problem.Purpose) >
                    objective.Evaluate(today.Build, problem.Profile.Weights, problem.Purpose));
    }

    [Fact]
    public void AltStart_RepeatsTheUnrestrictedAndPlatformStarts_Uncapped_UnlessPinned()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.AddRange([
            ComponentBuilder.New(Category.Cpu, "Intel Core i5-12400F").Price(600)
                .Spec("Socket", "LGA1700").Spec("MemoryType", "DDR4").Spec("TDP", "65"),
            ComponentBuilder.New(Category.Motherboard, "Gigabyte B760 DDR4").Price(450)
                .Spec("Socket", "LGA1700").Spec("RamType", "DDR4").Spec("FormFactor", "ATX"),
            ComponentBuilder.New(Category.Ram, "Kingston DDR4 16GB").Price(200).Spec("Type", "DDR4")
        ]);
        var problem = Engines.Problem(catalog, 12000m);
        problem = problem with { Profile = problem.Profile with { AltStartUncappedSlots = [Category.Gpu] } };
        var recorder = new RecordingSolver();

        new MultiStartSolver(recorder, Engines.Objective()).Solve(problem);

        const int platforms = 2;
        Assert.Equal(1 + platforms + 1 + platforms, recorder.Calls.Count);
        Assert.All(recorder.Calls.Take(1 + platforms), p => Assert.Empty(p.UncappedSlots));
        Assert.All(recorder.Calls.Skip(1 + platforms), p => Assert.Equal([Category.Gpu], p.UncappedSlots));

        recorder.Calls.Clear();
        var gpu = problem.Candidates[Category.Gpu][0];
        new MultiStartSolver(recorder, Engines.Objective()).Solve(problem with { Pinned = [gpu] });

        Assert.Equal(1 + platforms, recorder.Calls.Count);
    }

    [Fact]
    public void ShippedConfig_GivesOnlyGamingAnAltStart()
    {
        var profiles = TestConfig.Recommendation.Profiles;

        Assert.Equal([Category.Gpu], profiles[Purpose.Gaming].AltStartUncappedSlots);
        Assert.Empty(profiles[Purpose.Work].AltStartUncappedSlots);
        Assert.Empty(profiles[Purpose.Office].AltStartUncappedSlots);
    }

    [Fact]
    public void AltStart_OnATie_KeepsTheEarlierStart()
    {
        var problem = Engines.Problem(CatalogFactory.FullCoherentCatalog(), 12000m);
        var inner = new EmptyBuilds();

        var chosen = new MultiStartSolver(inner, Engines.Objective()).Solve(problem);

        Assert.True(inner.Runs.Count > 1);
        Assert.Same(inner.Runs[0], chosen);
    }

    private sealed class EmptyBuilds : IBuildSolver
    {
        public List<BuildSolution> Runs { get; } = [];

        public BuildSolution Solve(BuildProblem problem)
        {
            Runs.Add(new BuildSolution());
            return Runs[^1];
        }
    }
}
