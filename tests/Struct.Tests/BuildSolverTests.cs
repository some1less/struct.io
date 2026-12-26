using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring;
using Struct.DAL.Models;
using Struct.Evaluation;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class BuildSolverTests
{
    private static double Objective(BuildProblem problem, BuildSolution solution) =>
        Engines.Objective().Evaluate(solution.Build, problem.Profile.Weights, problem.Purpose);

    [Fact]
    public void Exact_SingleOptionCatalog_ReturnsThatCompleteBuild_WithinBudget()
    {
        var problem = Engines.Problem(CatalogFactory.FullCoherentCatalog(), 12000m);

        var solution = Engines.Exact().Solve(problem);

        Assert.Empty(solution.FailedSlots);
        Assert.Equal(8, solution.Build.Components.Count());
        Assert.True(solution.TotalPrice <= problem.Budget);
        Assert.False(solution.TimedOut);
    }

    [Fact]
    public void Exact_PrefersACompleteBuild_OverAHigherScoringPartialOne()
    {
        // At 8500 the 4090 only fits if the case is dropped; a build without a case is not a PC.
        var problem = Engines.Problem(CatalogFactory.UpgradableCatalog(), 8500m);

        var solution = Engines.Exact().Solve(problem);

        Assert.Empty(solution.FailedSlots);
        Assert.Contains("4060", solution.Build.Gpu!.Name);
    }

    [Fact]
    public void Exact_PastItsTimeLimit_StopsAndFlagsTheSolution()
    {
        var problem = Engines.Problem(CatalogFactory.FullCoherentCatalog(), 12000m);

        var solution = Engines.Exact(TestConfig.ExactSolver with { TimeLimit = TimeSpan.Zero }).Solve(problem);

        Assert.True(solution.TimedOut);
        Assert.Empty(solution.Build.Components);
        Assert.All(solution.FailedSlots, f => Assert.Contains("time limit", f.Reason));
    }

    [Fact]
    public void Exact_PastItsTimeLimit_KeepsTheSeedBuild()
    {
        var problem = Engines.Problem(CatalogFactory.UpgradableCatalog(), 9000m);
        var seed = Engines.MultiStart().Solve(problem);

        var solution = Engines.Exact(TestConfig.ExactSolver with { TimeLimit = TimeSpan.Zero }, Engines.MultiStart()).Solve(problem);

        Assert.True(solution.TimedOut);
        Assert.Empty(solution.FailedSlots);
        Assert.Equal(seed.Build.Components.Select(c => c.Id), solution.Build.Components.Select(c => c.Id));
    }

    public static TheoryData<int, Purpose> BruteForceCases()
    {
        var cases = new TheoryData<int, Purpose>();
        foreach (var purpose in Enum.GetValues<Purpose>())
        foreach (var budget in new[] { 5000, 7000, 8000, 9000, 10500, 13000 })
            cases.Add(budget, purpose);
        return cases;
    }

    // Several parts per slot at different prices, so the budget-aware bound cuts real branches.
    private static List<Component> BruteForceCatalog()
    {
        var catalog = CatalogFactory.GreedyTrapCatalog();
        catalog.AddRange([
            ComponentBuilder.New(Category.Gpu, "NVIDIA RTX 4060").Price(1200).Spec("TDP", "115").Spec("Length", "200"),
            ComponentBuilder.New(Category.Ram, "Corsair Vengeance 64GB DDR5").Price(1800)
                .Spec("Type", "DDR5").Spec("Capacity", "64").Spec("Speed", "6000").Spec("Modules", "2"),
            ComponentBuilder.New(Category.Ssd, "Samsung 990 Pro 2TB").Price(650).Spec("Capacity", "2 TB").Spec("Interface", "NVMe")
        ]);
        return catalog;
    }

    // Office ships without the bottleneck penalty; turning it on everywhere keeps Office, which fills the GPU last,
    // exercising the search order and the penalty-aware bound.
    private static readonly ObjectiveSettings PenaltyEverywhere = TestConfig.Objective with { BottleneckPurposes = null };

    [Theory]
    [MemberData(nameof(BruteForceCases))]
    public void Exact_WithOrWithoutASeed_FindsTheBruteForceOptimum(int budget, Purpose purpose)
    {
        var problem = Engines.Problem(BruteForceCatalog(), budget, purpose);
        var objective = Engines.Objective(PenaltyEverywhere);
        var best = BruteForce(problem, objective);

        foreach (var exact in new[] { Engines.Exact(objective: PenaltyEverywhere), Engines.Exact(seed: Engines.MultiStart(), objective: PenaltyEverywhere) })
        {
            var solution = exact.Solve(problem);
            Assert.False(solution.TimedOut);
            Assert.Equal(best.Filled, solution.Build.Components.Count());
            Assert.Equal(best.Objective, objective.Evaluate(solution.Build, problem.Profile.Weights, purpose), precision: 9);
        }
    }

    [Fact]
    public void BruteForceCatalog_HasOfficeOptimaTheBottleneckPenaltyShapes()
    {
        // Without a binding penalty the theory above would never exercise the penalty-aware bound.
        var noPenalty = new BuildObjective(new PerformanceScorer(new TestBenchmarks(), TestConfig.Scoring), PenaltyEverywhere with { BottleneckWeight = 0 });
        var withPenalty = Engines.Objective(PenaltyEverywhere);

        var penalised = BruteForceCases().Select(c => Engines.Problem(BruteForceCatalog(), (int)c[0], (Purpose)c[1]))
            .Where(p => p.Purpose == Purpose.Office)
            .Count(p =>
            {
                var build = BruteForce(p, withPenalty).Build;
                return noPenalty.Evaluate(build, p.Profile.Weights, p.Purpose) - withPenalty.Evaluate(build, p.Profile.Weights, p.Purpose) > 1e-9;
            });

        Assert.True(penalised > 0, "no Office optimum pays a bottleneck penalty");
    }

    // Every combination, each slot filled with any affordable compatible part or left empty; best by (filled, objective).
    private static (int Filled, double Objective, BuildContext Build) BruteForce(BuildProblem problem, BuildObjective objective)
    {
        var compat = new CompatibilityEngine(TestConfig.Compatibility, TestConfig.Scoring);
        var sequence = problem.Profile.Sequence;
        (int, double) best = (-1, double.NegativeInfinity);
        var bestBuild = new BuildContext();
        void Walk(int i, BuildContext build, decimal spent)
        {
            if (i == sequence.Count)
            {
                var score = (build.Components.Count(), objective.Evaluate(build, problem.Profile.Weights, problem.Purpose));
                if (score.CompareTo(best) > 0) (best, bestBuild) = (score, build);
                return;
            }
            foreach (var part in problem.Candidates[sequence[i]])
            {
                if (spent + part.Price > problem.Budget || !compat.CheckCompatibility(build, part).IsCompatible) continue;
                var next = build.Clone();
                next.Assign(part);
                Walk(i + 1, next, spent + part.Price);
            }
            Walk(i + 1, build, spent);
        }
        Walk(0, new BuildContext(), 0m);
        return (best.Item1, best.Item2, bestBuild);
    }

    [Fact]
    public void Exact_IsAtLeastAsGoodAs_GreedyLocalSearch_WhichIsAtLeastAsGoodAs_Greedy()
    {
        var problem = Engines.Problem(CatalogFactory.GreedyTrapCatalog(), 9000m);

        double greedy = Objective(problem, Engines.Greedy().Solve(problem));
        double local = Objective(problem, Engines.GreedyLocalSearch().Solve(problem));
        var exact = Engines.Exact().Solve(problem);

        Assert.Empty(exact.FailedSlots);
        Assert.True(Objective(problem, exact) >= local - 1e-9, $"exact {Objective(problem, exact)} < local {local}");
        Assert.True(local >= greedy - 1e-9, $"local {local} < greedy {greedy}");
    }

    [Fact]
    public void Greedy_LeavesBudgetUnspent_LocalSearchUpgradesWithIt()
    {
        var problem = Engines.Problem(CatalogFactory.UpgradableCatalog(), 9000m);

        var greedy = Engines.Greedy().Solve(problem);
        var local = Engines.GreedyLocalSearch().Solve(problem);

        Assert.Contains("4060", greedy.Build.Gpu!.Name);
        Assert.Contains("4090", local.Build.Gpu!.Name);
        Assert.True(Objective(problem, local) > Objective(problem, greedy));
        Assert.True(local.TotalPrice <= problem.Budget);
    }

    [Fact]
    public void LocalSearch_TellsPartsApart_WhenEveryCatalogIdIsZero()
    {
        // As in the harness: rows parsed from the catalog file never get a database Id.
        var catalog = CatalogFactory.UpgradableCatalog();
        var profile = TestConfig.Recommendation.Profiles[Purpose.Gaming];
        var problem = new BuildProblem(profile.Sequence.ToDictionary(c => c,
            c => (IReadOnlyList<Component>)catalog.Where(p => p.Category == c).ToList()), profile, Purpose.Gaming, 9000m);

        var build = Engines.GreedyLocalSearch().Solve(problem).Build;

        Assert.All(catalog, c => Assert.Equal(0, c.Id));
        Assert.Contains("4090", build.Gpu!.Name);
    }

    [Fact]
    public void LocalSearch_SpendsTheLeftoverWhereItBuysMostPerZloty_NotOnAnExpensiveSsd()
    {
        // Greedy leaves 2750 unspent. A 4 TB SSD for all of it gains 0.010; RAM (+1300) and board (+1200)
        // upgrades gain 0.008 + 0.006 together. Ranked by Δobjective alone, the SSD is bought and nothing else fits.
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.AddRange([
            ComponentBuilder.New(Category.Ssd, "Samsung 990 Pro 4TB").Price(3150)
                .Spec("Capacity", "4 TB").Spec("Interface", "NVMe"),
            ComponentBuilder.New(Category.Ram, "Corsair Vengeance 64GB DDR5").Price(1800)
                .Spec("Type", "DDR5").Spec("Capacity", "64").Spec("Speed", "6000").Spec("Modules", "2"),
            ComponentBuilder.New(Category.Motherboard, "ASUS X670E Hero").Price(2000)
                .Spec("Socket", "AM5").Spec("RamType", "DDR5").Spec("FormFactor", "ATX").Spec("RamSlots", "4")
        ]);
        var scores = catalog.ToDictionary(c => c.Name, _ => 0.5);
        scores["Samsung 990 Pro 4TB"] = 0.5 + 0.010 / 0.07;
        scores["Corsair Vengeance 64GB DDR5"] = 0.5 + 0.008 / 0.10;
        scores["ASUS X670E Hero"] = 0.5 + 0.006 / 0.12;

        var build = Engines.GreedyLocalSearch(new FixedScorer(scores)).Solve(Engines.Problem(catalog, 10000m)).Build;

        Assert.Equal("Samsung 990 Pro 1TB", build[Category.Ssd]!.Name);
        Assert.Equal("Corsair Vengeance 64GB DDR5", build.Ram!.Name);
        Assert.Equal("ASUS X670E Hero", build.Motherboard!.Name);
    }

    private static (List<Component> Catalog, FixedScorer Scorer) ExchangeCatalog()
    {
        // Greedy spends 7250 of 7600. The 64 GB kit is +600, so no single move buys it, and the cheaper SSD alone
        // lowers the objective. Together they cost +300 and gain 0.10·0.4 − 0.07·0.1 = 0.033.
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.AddRange([
            ComponentBuilder.New(Category.Ram, "Kit 64GB DDR5").Price(1100)
                .Spec("Type", "DDR5").Spec("Capacity", "64").Spec("Speed", "6000").Spec("Modules", "2"),
            ComponentBuilder.New(Category.Ssd, "Budget 1TB").Price(100).Spec("Capacity", "1000").Spec("Interface", "NVMe")
        ]);
        var scores = catalog.ToDictionary(c => c.Name, _ => 0.5);
        scores["Kit 64GB DDR5"] = 0.9;
        scores["Budget 1TB"] = 0.4;
        return (catalog, new FixedScorer(scores));
    }

    [Fact]
    public void LocalSearch_PaysForAnUpgrade_WithACheaperPartInAnotherSlot()
    {
        var (catalog, scorer) = ExchangeCatalog();
        var problem = Engines.Problem(catalog, 7600m);

        var greedy = new GreedySolver(new CompatibilityEngine(TestConfig.Compatibility, TestConfig.Scoring), scorer, TestConfig.Recommendation).Solve(problem);
        var local = Engines.GreedyLocalSearch(scorer).Solve(problem);

        Assert.Equal("Corsair Vengeance 32GB DDR5", greedy.Build.Ram!.Name);
        Assert.Equal("Kit 64GB DDR5", local.Build.Ram!.Name);
        Assert.Equal("Budget 1TB", local.Build[Category.Ssd]!.Name);
    }

    [Fact]
    public void LocalSearch_NeverPaysForAnUpgrade_WithAPinnedPart()
    {
        var (catalog, scorer) = ExchangeCatalog();
        var problem = Engines.Problem(catalog, 7600m);
        var pinned = problem.Candidates[Category.Ssd].Single(c => c.Name != "Budget 1TB");

        var build = Engines.GreedyLocalSearch(scorer).Solve(problem with { Pinned = [pinned] }).Build;

        Assert.Same(pinned, build[Category.Ssd]);
        Assert.Equal("Corsair Vengeance 32GB DDR5", build.Ram!.Name);
    }

    [Fact]
    public void LocalSearch_TakesACheaperPartThatImprovesTheObjective()
    {
        // The 4070 outscores the CPU by far more than the threshold; the cheaper 4060 loses 0.35·0.39 of GPU score
        // but cuts the penalty by 0.5·(√0.64 − √0.25) = 0.15, at a negative Δprice.
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(ComponentBuilder.New(Category.Gpu, "NVIDIA RTX 4060").Price(1200)
            .Spec("VRAM", "8").Spec("TDP", "115").Spec("Length", "200"));
        var scores = catalog.ToDictionary(c => c.Name, _ => 0.5);
        scores["AMD Ryzen 7 7800X3D"] = 0.01;
        scores["NVIDIA RTX 4070"] = 0.64;
        scores["NVIDIA RTX 4060"] = 0.25;

        var solution = Engines.GreedyLocalSearch(new FixedScorer(scores)).Solve(Engines.Problem(catalog, 7500m));

        Assert.Equal("NVIDIA RTX 4060", solution.Build.Gpu!.Name);
        Assert.Equal(7250m - 1400m, solution.TotalPrice);
    }

    [Fact]
    public void Greedy_ReservesTheCheapestPart_ForEveryLaterSlot()
    {
        // With slot caps out of the way, GPU-first greedy would buy the 4090 (4000) and leave 3000 for parts costing 4900.
        var settings = TestConfig.Recommendation with { SlotBudgetTolerance = 10m };

        var solution = Engines.Greedy(settings).Solve(Engines.Problem(CatalogFactory.UpgradableCatalog(), 7000m));

        Assert.Empty(solution.FailedSlots);
        Assert.Contains("4060", solution.Build.Gpu!.Name);
    }

    [Fact]
    public void Greedy_KeepsTheMoney_ForASlotItSkipped_AndLocalSearchFillsIt()
    {
        // The catalog costs 7250; at 7300 the CPU slot cap (~1750) skips the only CPU (1800). The SSD slot cap could
        // afford the 2 TB drive (650), but then the skipped CPU would no longer fit.
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Add(ComponentBuilder.New(Category.Ssd, "Samsung 990 Pro 2TB").Price(650)
            .Spec("Capacity", "2 TB").Spec("Interface", "NVMe"));
        var problem = Engines.Problem(catalog, 7300m);

        var greedy = Engines.Greedy().Solve(problem);
        var local = Engines.GreedyLocalSearch().Solve(problem);

        Assert.Equal("Cpu", Assert.Single(greedy.FailedSlots).Category);
        Assert.Contains("1TB", greedy.Build[Category.Ssd]!.Name);
        Assert.Empty(local.FailedSlots);
        Assert.Equal(7250m, local.TotalPrice);
    }

    // An sTR5 CPU that the cooler takes and no board does.
    private static (List<Component> Catalog, Component Orphan) WithOrphanCpu()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Single(c => c.Category == Category.Cooler).TechnicalSpecs["CpuSockets"] += ", sTR5";
        Component orphan = ComponentBuilder.New(Category.Cpu, "Orphan sTR5 CPU").Price(3000)
            .Spec("Socket", "sTR5").Spec("MemoryType", "DDR5").Spec("TDP", "200")
            .Spec("Cores", "24").Spec("Threads", "48").Spec("BaseClock", "4.2").Spec("BoostClock", "5.3");
        catalog.Add(orphan);
        return (catalog, orphan);
    }

    [Fact]
    public void Greedy_DoesNotBuyACpu_ThatNoBoardFits()
    {
        var (catalog, orphan) = WithOrphanCpu();

        var solution = Engines.Greedy().Solve(Engines.Problem(catalog, 15000m, Purpose.Work));

        Assert.Empty(solution.FailedSlots);
        Assert.NotEqual(orphan.Name, solution.Build.Cpu!.Name);
    }

    [Fact]
    public void Greedy_WithAPinThatClosesASlot_StillFillsEveryOtherSlot()
    {
        var (catalog, orphan) = WithOrphanCpu();
        var problem = Engines.Problem(catalog, 15000m, Purpose.Work) with { Pinned = [orphan] };

        var solution = Engines.Greedy().Solve(problem);

        Assert.Equal("Motherboard", Assert.Single(solution.FailedSlots).Category);
        Assert.Equal(7, solution.Build.Components.Count());
    }

    [Fact]
    public void LocalSearch_RepairsTheBuild_ByChangingAPart_SoTheEmptySlotFits()
    {
        // Only the Mini-ITX case takes the 4090 (304 mm) and the only board is ATX. The reserve prices each slot alone,
        // so greedy buys the 4090 and then neither the board nor the case can go in without closing the other.
        // Swapping to the 4060 (200 mm) opens the short ATX case.
        var catalog = CatalogFactory.UpgradableCatalog().Where(c => c.Category != Category.Case).ToList();
        catalog.Add(ComponentBuilder.New(Category.Case, "Compact mid-tower").Price(400)
            .Spec("SupportedMotherboards", "ATX, Micro-ATX, Mini-ITX").Spec("MaxGpuLength", "280").Spec("MaxCoolerHeight", "170"));
        catalog.Add(ComponentBuilder.New(Category.Case, "Long Mini-ITX case").Price(400)
            .Spec("SupportedMotherboards", "Mini-ITX").Spec("MaxGpuLength", "360").Spec("MaxCoolerHeight", "170"));
        var problem = Engines.Problem(catalog, 9000m);
        var settings = TestConfig.Recommendation with { SlotBudgetTolerance = 10m };

        var greedy = Engines.Greedy(settings).Solve(problem);
        var local = Engines.GreedyLocalSearch(settings).Solve(problem);

        Assert.Equal(["Motherboard", "Case"], greedy.FailedSlots.Select(f => f.Category));
        Assert.Contains("4090", greedy.Build.Gpu!.Name);
        Assert.Empty(local.FailedSlots);
        Assert.Contains("4060", local.Build.Gpu!.Name);
    }

    [Fact]
    public void LocalSearch_KeepsTheMoneyForACard_ThatFitsThePinnedPsuOnlyWithALowPowerCpu()
    {
        // The pinned 400 W PSU feeds the card with the 35 W CPU (371 W), not with the 65 W assumed while there is no CPU (410 W).
        // The cheap card needs more than the PSU gives, so only the reserve knows what the card slot costs.
        var catalog = CatalogFactory.FullCoherentCatalog().Where(c => c.Category is not (Category.Gpu or Category.Psu or Category.Ssd)).ToList();
        catalog.Single(c => c.Category == Category.Cpu).TechnicalSpecs["TDP"] = "35";
        catalog.Single(c => c.Category == Category.Ram).Price = 800;
        Component psu = ComponentBuilder.New(Category.Psu, "400 W PSU").Price(450).Spec("Wattage", "400");
        catalog.AddRange([
            psu,
            ComponentBuilder.New(Category.Gpu, "Card").Price(3300).Spec("TDP", "200").Spec("Length", "240"),
            ComponentBuilder.New(Category.Gpu, "Hungry card").Price(500).Spec("TDP", "300").Spec("Length", "240"),
            ComponentBuilder.New(Category.Ssd, "SSD 1TB").Price(1100),
            ComponentBuilder.New(Category.Ssd, "SSD 2TB").Price(1800),
            ComponentBuilder.New(Category.Motherboard, "Better board").Price(900)
                .Spec("Socket", "AM5").Spec("RamType", "DDR5").Spec("FormFactor", "ATX").Spec("RamSlots", "4").Spec("MaxRam", "128")
        ]);
        var scores = catalog.ToDictionary(c => c.Name, _ => 0.5);
        (scores["SSD 1TB"], scores["SSD 2TB"], scores["Better board"], scores["Card"]) = (0.2, 1.0, 1.0, 0.3);
        var problem = Engines.Problem(catalog, 9000m) with { Pinned = [psu] };

        var local = Engines.GreedyLocalSearch(new FixedScorer(scores)).Solve(problem);

        Assert.Equal("Card", local.Build.Gpu?.Name);
        Assert.Equal("SSD 1TB", local.Build[Category.Ssd]?.Name);
    }

    [Fact]
    public void LocalSearch_TakesACpuUpgrade_ThatNeedsAStrongerCooler_AsOnePairMove()
    {
        // The hot CPU does not fit the Office CPU slot budget, so greedy buys the cool one. The hot CPU alone breaks the cooler rule
        // and a stronger cooler alone gains nothing; together they are an upgrade.
        var catalog = CatalogFactory.FullCoherentCatalog().Where(c => c.Category is not (Category.Cpu or Category.Cooler)).ToList();
        catalog.Add(ComponentBuilder.New(Category.Cpu, "Cool CPU").Price(1000)
            .Spec("Socket", "AM5").Spec("MemoryType", "DDR5").Spec("TDP", "65"));
        catalog.Add(ComponentBuilder.New(Category.Cpu, "Hot CPU").Price(3000)
            .Spec("Socket", "AM5").Spec("MemoryType", "DDR5").Spec("TDP", "250"));
        catalog.Add(ComponentBuilder.New(Category.Cooler, "Weak air").Price(100)
            .Spec("CpuSockets", "AM5").Spec("WaterCooled", "False").Spec("Height", "90"));
        catalog.Add(ComponentBuilder.New(Category.Cooler, "Strong AIO").Price(500)
            .Spec("CpuSockets", "AM5").Spec("WaterCooled", "True").Spec("RadiatorSize", "360"));
        var scorer = new FixedScorer(new() { ["Cool CPU"] = 0.3, ["Hot CPU"] = 0.9 });
        var problem = Engines.Problem(catalog, 9000m, Purpose.Office);

        var greedy = new GreedySolver(new CompatibilityEngine(TestConfig.Compatibility, TestConfig.Scoring), scorer, TestConfig.Recommendation).Solve(problem);
        var local = Engines.GreedyLocalSearch(scorer).Solve(problem);

        Assert.Equal("Cool CPU", greedy.Build.Cpu!.Name);
        Assert.Equal("Hot CPU", local.Build.Cpu!.Name);
        Assert.Equal("Strong AIO", local.Build.Cooler!.Name);
    }

    [Fact]
    public void LocalSearch_FillsAnEmptySlot_OnlyWithWhatLeavesTheOtherEmptySlotAffordable()
    {
        // Greedy skips the RAM and both SSDs (each costs more than its slot budget) and keeps the cheaper board for them.
        // 2650 zł is left. The 2 TB SSD with the better board gains the most per złoty but leaves 750 for a 1500 RAM,
        // and no single change frees enough after it; only the reserve keeps the RAM affordable.
        var catalog = CatalogFactory.FullCoherentCatalog().Where(c => c.Category is not (Category.Ram or Category.Ssd)).ToList();
        catalog.AddRange([
            ComponentBuilder.New(Category.Ram, "RAM 32GB").Price(1500)
                .Spec("Type", "DDR5").Spec("Capacity", "32").Spec("Speed", "6000").Spec("Modules", "2"),
            ComponentBuilder.New(Category.Ssd, "SSD 1TB").Price(1100).Spec("Capacity", "1000").Spec("Interface", "NVMe"),
            ComponentBuilder.New(Category.Ssd, "SSD 2TB").Price(1800).Spec("Capacity", "2000").Spec("Interface", "NVMe"),
            ComponentBuilder.New(Category.Motherboard, "Better board").Price(900)
                .Spec("Socket", "AM5").Spec("RamType", "DDR5").Spec("FormFactor", "ATX").Spec("RamSlots", "4").Spec("MaxRam", "128")
        ]);
        var scores = catalog.ToDictionary(c => c.Name, _ => 0.5);
        scores["RAM 32GB"] = 0.3;
        scores["SSD 1TB"] = 0.2;
        scores["SSD 2TB"] = 1.0;
        scores["Better board"] = 1.0;
        var scorer = new FixedScorer(scores);
        var problem = Engines.Problem(catalog, 9000m);

        var greedy = new GreedySolver(new CompatibilityEngine(TestConfig.Compatibility, TestConfig.Scoring), scorer, TestConfig.Recommendation).Solve(problem);
        var local = Engines.GreedyLocalSearch(scorer).Solve(problem);

        Assert.Equal(["Ram", "Ssd"], greedy.FailedSlots.Select(f => f.Category).Order());
        Assert.Equal("MSI B650 Tomahawk", greedy.Build.Motherboard!.Name);
        Assert.Empty(local.FailedSlots);
        Assert.Equal("SSD 1TB", local.Build[Category.Ssd]!.Name);
    }

    [LocalCatalogFact]
    public void MultiStart_LowBudgetGaming_IsCompleteAndCloseToExact()
    {
        // Harness v9: 7 of 8 slots at 3000 zł, a Pentium + GT 1030 at 54–57 % of exact at 3125 and 3250 zł.
        var harness = EvaluationSetup.FromRepo(LocalCatalogFactAttribute.RepoRoot(), EvaluationSetup.DefaultCatalog);

        var misses = harness.Grid([3000m, 3125m, 3250m])
            .Where(r => r is { Purpose: Purpose.Gaming, Solver: "multistart" } && !(r.Complete && r.PctOfOptimal >= 95))
            .Select(r => $"{r.Budget}: {r.Filled} slots, {r.PctOfOptimal:F2} % of exact, {r.Cpu} + {r.Gpu}")
            .ToList();

        Assert.True(misses.Count == 0, string.Join("\n", misses));
    }

    [LocalCatalogFact]
    public void LocalSearch_CompletesTheBuild_WhereExactDid()
    {
        // Harness v3 cells where exact filled more slots than greedy+LS.
        var catalog = EvaluationSetup.FromRepo(LocalCatalogFactAttribute.RepoRoot(), EvaluationSetup.DefaultCatalog).Catalog;
        (decimal Budget, Purpose Purpose, int Slots)[] cells =
        [
            (3000m, Purpose.Gaming, 8), (4000m, Purpose.Gaming, 8), (5000m, Purpose.Gaming, 8), (6000m, Purpose.Gaming, 8),
            (3000m, Purpose.Work, 8), (4000m, Purpose.Work, 8), (3000m, Purpose.Office, 7),
        ];

        var misses = cells
            .Select(c => (Cell: c, Solution: Engines.GreedyLocalSearch().Solve(Engines.Problem(catalog, c.Budget, c.Purpose))))
            .Where(r => r.Solution.Build.Components.Count() < r.Cell.Slots)
            .Select(r => $"{r.Cell.Purpose} @ {r.Cell.Budget}: missing {string.Join(", ", r.Solution.FailedSlots.Select(f => f.Category))}" +
                         $" at {r.Solution.TotalPrice} zł — {string.Join(" | ", r.Solution.Build.Components.Select(p => $"{p.Category} {p.Name} {p.Price}"))}")
            .ToList();

        Assert.True(misses.Count == 0, string.Join("\n", misses));
    }

    [Fact]
    public void MultiStart_RunsInnerOncePerPlatform_EachRestrictedToOnePlatform()
    {
        // Spec strings differ in spaces and case, as in scraped data; a part without the spec joins no platform.
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.AddRange([
            ComponentBuilder.New(Category.Cpu, "Intel Core i5-12400F").Price(600)
                .Spec("Socket", "LGA 1700").Spec("MemoryType", "DDR4, DDR5").Spec("TDP", "65"),
            ComponentBuilder.New(Category.Cpu, "CPU without socket").Price(500),
            ComponentBuilder.New(Category.Motherboard, "Gigabyte B760 DDR4").Price(450)
                .Spec("Socket", "LGA1700").Spec("RamType", "ddr4").Spec("FormFactor", "ATX"),
            ComponentBuilder.New(Category.Motherboard, "Board without RamType").Price(400).Spec("Socket", "AM5"),
            ComponentBuilder.New(Category.Ram, "Kingston DDR4 16GB").Price(200).Spec("Type", "DDR4")
        ]);
        var problem = Engines.Problem(catalog, 12000m);
        problem = problem with { Profile = problem.Profile with { AltStartUncappedSlots = new() } };
        var recorder = new RecordingSolver();

        new MultiStartSolver(recorder, Engines.Objective()).Solve(problem);

        Assert.Same(problem, recorder.Calls[0]);
        var starts = recorder.Calls.Skip(1).ToList();
        Assert.Equal(2, starts.Count);
        var lga = Assert.Single(starts, p => p.Candidates[Category.Motherboard].Any(b => b.Name == "Gigabyte B760 DDR4"));
        var am5 = Assert.Single(starts, p => p != lga);
        Assert.Equal(["Intel Core i5-12400F"], lga.Candidates[Category.Cpu].Select(c => c.Name));
        Assert.Equal(["Gigabyte B760 DDR4"], lga.Candidates[Category.Motherboard].Select(c => c.Name));
        Assert.Equal(["Kingston DDR4 16GB"], lga.Candidates[Category.Ram].Select(c => c.Name));
        Assert.Equal(["AMD Ryzen 7 7800X3D"], am5.Candidates[Category.Cpu].Select(c => c.Name));
        Assert.Equal(["MSI B650 Tomahawk"], am5.Candidates[Category.Motherboard].Select(c => c.Name));
        Assert.Equal(["Corsair Vengeance 32GB DDR5"], am5.Candidates[Category.Ram].Select(c => c.Name));
        foreach (var start in starts)
        foreach (var slot in problem.Candidates.Keys.Except([Category.Cpu, Category.Motherboard, Category.Ram]))
            Assert.Same(problem.Candidates[slot], start.Candidates[slot]);
    }

    [Fact]
    public void MultiStart_FindsTheBuildOnAnotherPlatform_ThatGreedyLocalSearchMisses()
    {
        // Work fills the CPU first: the stronger AM5 CPU still leaves room for its DDR5 kit and the weak GPU, so greedy
        // takes it, and the DDR5 money is what the strong GPU needs. Moving to AM4 changes CPU, board and RAM at once.
        var catalog = CatalogFactory.FullCoherentCatalog()
            .Where(c => c.Category is not (Category.Cpu or Category.Gpu or Category.Motherboard or Category.Ram)).ToList();
        catalog.AddRange([
            ComponentBuilder.New(Category.Cpu, "AM5 CPU").Price(1000).Spec("Socket", "AM5").Spec("MemoryType", "DDR5").Spec("TDP", "105"),
            ComponentBuilder.New(Category.Cpu, "AM4 CPU").Price(600).Spec("Socket", "AM4").Spec("MemoryType", "DDR4").Spec("TDP", "65"),
            ComponentBuilder.New(Category.Motherboard, "AM5 board").Price(500).Spec("Socket", "AM5").Spec("RamType", "DDR5").Spec("FormFactor", "ATX"),
            ComponentBuilder.New(Category.Motherboard, "AM4 board").Price(400).Spec("Socket", "AM4").Spec("RamType", "DDR4").Spec("FormFactor", "ATX"),
            ComponentBuilder.New(Category.Ram, "DDR5 kit").Price(900).Spec("Type", "DDR5"),
            ComponentBuilder.New(Category.Ram, "DDR4 kit").Price(200).Spec("Type", "DDR4"),
            ComponentBuilder.New(Category.Gpu, "Weak GPU").Price(800).Spec("TDP", "100").Spec("Length", "200"),
            ComponentBuilder.New(Category.Gpu, "Strong GPU").Price(2000).Spec("TDP", "200").Spec("Length", "240")
        ]);
        var scores = catalog.ToDictionary(c => c.Name, _ => 0.5);
        (scores["AM5 CPU"], scores["AM4 CPU"], scores["Weak GPU"], scores["Strong GPU"]) = (0.9, 0.8, 0.4, 0.9);
        var scorer = new FixedScorer(scores);
        var problem = Engines.Problem(catalog, 4800m, Purpose.Work);
        double Objective(BuildSolution s) => new BuildObjective(scorer, TestConfig.Objective).Evaluate(s.Build, problem.Profile.Weights, Purpose.Work);

        var local = Engines.GreedyLocalSearch(scorer).Solve(problem);
        var multi = Engines.MultiStart(scorer).Solve(problem);

        Assert.Equal(("AM5 CPU", "Weak GPU"), (local.Build.Cpu!.Name, local.Build.Gpu!.Name));
        Assert.Equal(("AM4 CPU", "Strong GPU"), (multi.Build.Cpu!.Name, multi.Build.Gpu!.Name));
        Assert.Equal(8, multi.Build.Components.Count());
        Assert.True(Objective(multi) > Objective(local), $"multi {Objective(multi)} <= local {Objective(local)}");
    }

    [Fact]
    public void MultiStart_OnATie_KeepsTheUnrestrictedRun()
    {
        // A kit without Type joins no platform, so every platform run ties with a different kit.
        var catalog = CatalogFactory.UpgradableCatalog();
        var kit = catalog.Single(c => c.Category == Category.Ram);
        Component untyped = ComponentBuilder.New(Category.Ram, kit.Name).Price(kit.Price)
            .Spec("Capacity", "32").Spec("Speed", "6000").Spec("Modules", "2");
        catalog.Insert(0, untyped);
        var problem = Engines.Problem(catalog, 9000m);

        var local = Engines.GreedyLocalSearch().Solve(problem);
        var multi = Engines.MultiStart().Solve(problem);

        Assert.Same(untyped, local.Build.Ram);
        Assert.Equal(local.Build.Components.Select(c => c.Id), multi.Build.Components.Select(c => c.Id));
    }

    [Fact]
    public void MultiStart_KeepsTheFullestBuild_ThenTheHighestObjective_AndTheEarlierOnATie()
    {
        // The third run is the answer. "c" has the highest objective but one slot fewer: it must lose both as the
        // current best and as a later run. The last run ties with the answer.
        string[] sockets = ["AM4", "AM5", "LGA1700", "LGA1851"];
        var boards = sockets.Select(s =>
            ComponentBuilder.New(Category.Motherboard, s).Spec("Socket", s).Spec("RamType", "DDR5").Build());
        var problem = Engines.Problem(boards, 12000m, Purpose.Work);
        var scorer = new FixedScorer(new() { ["a"] = 0.1, ["b"] = 0.2, ["c"] = 0.9 });
        BuildSolution Run(string score, bool gpu = true) => new()
        {
            Build = new BuildContext
            {
                Cpu = ComponentBuilder.New(Category.Cpu, score).Build(),
                Gpu = gpu ? ComponentBuilder.New(Category.Gpu, score).Build() : null
            }
        };
        var runs = new[] { Run("c", gpu: false), Run("a"), Run("b"), Run("c", gpu: false), Run("b") };
        var inner = new ScriptedSolver(runs);

        var chosen = new MultiStartSolver(inner, new BuildObjective(scorer, TestConfig.Objective)).Solve(problem);

        Assert.Equal(runs.Length, inner.Calls);
        Assert.Same(runs[2], chosen);
    }

    private sealed class ScriptedSolver(IReadOnlyList<BuildSolution> runs) : IBuildSolver
    {
        public int Calls { get; private set; }

        public BuildSolution Solve(BuildProblem problem) => runs[Calls++];
    }

    [Fact]
    public void Exact_ReportsEveryUnfillableSlot_WithNominalSlotBudgets()
    {
        var problem = Engines.Problem(CatalogFactory.FullCoherentCatalog(), 100m);

        var solution = Engines.Exact().Solve(problem);

        Assert.Equal(problem.Profile.Sequence.Select(c => c.ToString()), solution.FailedSlots.Select(f => f.Category));
        Assert.Equal(100m * (decimal)problem.Profile.Weights[Category.Gpu], solution.AllocatedBudgets[Category.Gpu]);
    }

    // Only the CPU and GPU score; a pricey PSU sits first in the list so list order cannot pick the cheap one.
    private static (List<Component> Catalog, FixedScorer Scorer) UnscoredPsuCatalog()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        catalog.Insert(0, ComponentBuilder.New(Category.Psu, "Pricey PSU 850").Price(900)
            .Spec("Wattage", "850").Spec("Efficiency", "Gold").Spec("Modular", "Full"));
        catalog.Add(ComponentBuilder.New(Category.Gpu, "NVIDIA RTX 4080").Price(3100)
            .Spec("VRAM", "16").Spec("TDP", "250").Spec("Length", "260"));
        var scores = new Dictionary<string, double>
        {
            ["AMD Ryzen 7 7800X3D"] = 0.8, ["NVIDIA RTX 4070"] = 0.5, ["NVIDIA RTX 4080"] = 0.8
        };
        return (catalog, new FixedScorer(scores));
    }

    [Fact]
    public void Greedy_OnEqualScore_PicksTheCheapestCompatiblePart()
    {
        var (catalog, scorer) = UnscoredPsuCatalog();
        var solution = new GreedySolver(new CompatibilityEngine(TestConfig.Compatibility, TestConfig.Scoring), scorer, TestConfig.Recommendation)
            .Solve(Engines.Problem(catalog, 12000m));

        Assert.Equal("Corsair RM750e", solution.Build.Psu!.Name);
    }

    [Fact]
    public void Greedy_OnEqualScoreAndPrice_PicksTheLowerId()
    {
        var catalog = CatalogFactory.FullCoherentCatalog();
        var first = catalog.Single(c => c.Category == Category.Gpu);
        Component second = ComponentBuilder.New(Category.Gpu, first.Name).Price(first.Price)
            .Spec("TDP", "200").Spec("Length", "240");
        catalog.Add(second);
        var problem = Engines.Problem(catalog, 12000m);
        (first.Id, second.Id) = (second.Id, first.Id);

        Assert.Same(second, Engines.Greedy().Solve(problem).Build.Gpu);
    }

    [Fact]
    public void Exact_TopK_KeepsTheCheapestPart_WhenScoresTie()
    {
        var (catalog, scorer) = UnscoredPsuCatalog();
        var exact = new ExactBuildSolver(new CompatibilityEngine(TestConfig.Compatibility, TestConfig.Scoring),
            new BuildObjective(scorer, TestConfig.Objective), scorer, TestConfig.ExactSolver with { TopKPerCategory = 1 });

        var solution = exact.Solve(Engines.Problem(catalog, 12000m));

        Assert.Equal("Corsair RM750e", solution.Build.Psu!.Name);
    }

    [Fact]
    public void MultiStart_OnEqualObjective_PrefersTheCheaperBuild()
    {
        var (catalog, scorer) = UnscoredPsuCatalog();
        var problem = Engines.Problem(catalog, 12000m);
        var pricey = problem.Candidates[Category.Psu].Where(p => p.Price > 800).ToList();
        var dear = Engines.GreedyLocalSearch(scorer).Solve(problem with
        {
            Candidates = problem.Candidates.ToDictionary(c => c.Key, c => c.Key == Category.Psu ? pricey : c.Value)
        });
        var cheap = Engines.GreedyLocalSearch(scorer).Solve(problem);

        var chosen = new MultiStartSolver(new SequenceSolver(dear, cheap), new BuildObjective(scorer, TestConfig.Objective))
            .Solve(problem);

        Assert.Same(cheap, chosen);
    }

    [Fact]
    public void LocalSearch_FreesMoneyFromUnscoredSlots_ForAScoredUpgrade()
    {
        // The 4080 costs 500 more and nothing is left. Each dear unscored part frees 300, so only both swaps pay for it;
        // an exchange move swaps down one part only.
        var (catalog, scorer) = UnscoredPsuCatalog();
        catalog.AddRange([
            ComponentBuilder.New(Category.Ssd, "Pricey SSD").Price(700).Spec("Capacity", "1000"),
            ComponentBuilder.New(Category.Case, "Pricey case").Price(700)
                .Spec("SupportedMotherboards", "ATX").Spec("MaxGpuLength", "360").Spec("MaxCoolerHeight", "170")
        ]);
        // Only greedy sees a score on the pricey parts, so it buys them; the objective does not.
        var greedyScorer = new FixedScorer(new() { ["NVIDIA RTX 4070"] = 1, ["Pricey SSD"] = 1, ["Pricey case"] = 1 });
        var compat = new CompatibilityEngine(TestConfig.Compatibility, TestConfig.Scoring);
        var greedy = new GreedySolver(compat, greedyScorer, TestConfig.Recommendation with { SlotBudgetTolerance = 10m });
        var problem = Engines.Problem(catalog, 7850m);

        var start = greedy.Solve(problem);
        var solution = new GreedyLocalSearchSolver(greedy, compat, new BuildObjective(scorer, TestConfig.Objective)).Solve(problem);

        Assert.Equal(("Pricey SSD", "Pricey case", 7850m),
            (start.Build[Category.Ssd]!.Name, start.Build[Category.Case]!.Name, start.TotalPrice));
        Assert.Equal("NVIDIA RTX 4080", solution.Build.Gpu!.Name);
    }

    private sealed class SequenceSolver(params BuildSolution[] solutions) : IBuildSolver
    {
        private int _i;
        public BuildSolution Solve(BuildProblem problem) => solutions[_i++ % solutions.Length];
    }
}
