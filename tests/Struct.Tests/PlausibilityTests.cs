using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.DAL.Models;
using Struct.Evaluation;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class PlausibilityTests
{
    private static readonly CompatibilityEngine Compat = new(TestConfig.Compatibility, TestConfig.Scoring);
    // Required power of the default build below: (100 + 200 + 50) * 1.3 = 455 W, so the PSU limit is 910 W.
    private static readonly double[] CatalogPsus = [450, 750, 1000];

    private static Component Cpu(string name = "Ryzen 5 7600", decimal price = 1000) =>
        ComponentBuilder.New(Category.Cpu, name).Price(price).Spec("TDP", "100");
    private static Component Gpu(decimal price = 2000) => ComponentBuilder.New(Category.Gpu, "RTX").Price(price).Spec("TDP", "200");
    private static Component Psu(int watts) => ComponentBuilder.New(Category.Psu, "PSU").Price(300).Spec("Wattage", watts.ToString());
    private static Component Ram(int gb, int modules, decimal price = 300) =>
        ComponentBuilder.New(Category.Ram, "RAM").Price(price).Spec("Capacity", gb.ToString()).Spec("Modules", modules.ToString());
    private static Component Ssd(int gb) => ComponentBuilder.New(Category.Ssd, "SSD").Price(300).Spec("Capacity", gb.ToString());

    private static BuildContext Build(params Component[] parts)
    {
        var build = new BuildContext();
        foreach (var p in parts) build.Assign(p);
        return build;
    }

    private static List<Finding> Check(BuildContext build, Purpose purpose, decimal budget, string rule, double[]? psus = null) =>
        Plausibility.Check(build, purpose, budget, Compat, psus ?? CatalogPsus).Where(f => f.Rule == rule).ToList();

    [Fact]
    public void RuleTable_HasUniqueNames_ForEveryRule()
    {
        Assert.Equal(13, Plausibility.Rules.Select(r => r.Name).Distinct().Count());
    }

    [Fact]
    public void PsuOversized_Passes_WithinTwiceTheRequiredWatts()
    {
        Assert.Empty(Check(Build(Cpu(), Gpu(), Psu(750)), Purpose.Gaming, 9000, "psu_oversized"));
    }

    [Fact]
    public void PsuOversized_Fails_WhenACatalogPsuFitsTheRange()
    {
        var f = Assert.Single(Check(Build(Cpu(), Gpu(), Psu(1000)), Purpose.Gaming, 9000, "psu_oversized", [750, 1000]));
        Assert.Equal(Plausibility.Violation, f.Status);
    }

    [Fact]
    public void PsuOversized_IsExempt_WhenNoCatalogPsuFitsTheRange()
    {
        var f = Assert.Single(Check(Build(Cpu(), Gpu(), Psu(1000)), Purpose.Gaming, 9000, "psu_oversized", [1000]));
        Assert.Equal(Plausibility.Exempt, f.Status);
    }

    [Fact]
    public void MonotonicCpu_ReportsAWeakerPart_OncePerFall()
    {
        var scorer = new FixedScorer(new() { ["A"] = 0.5, ["B"] = 0.7, ["C"] = 0.6 });
        var cpu = (string n) => Build(ComponentBuilder.New(Category.Cpu, n));

        var findings = Plausibility.WeakerParts("exact", Purpose.Gaming, [(3000m, cpu("A")), (4000m, cpu("B")), (5000m, cpu("C")), (6000m, cpu("C"))], scorer).ToList();

        var f = Assert.Single(findings);
        Assert.Equal(("cpu_weaker_at_higher_budget", Plausibility.Report, 5000m, "C"), (f.Rule, f.Status, f.Budget, f.Part));
        Assert.Contains("budget 4000: B", f.Detail);
    }

    [Fact]
    public void WorseBuild_IsAViolation_AgainstTheBestCheaperBuild_NotOnlyTheStepBelow()
    {
        (decimal, BuildContext, double)[] builds = [(3000m, Build(), 0.7), (4000m, Build(), 0.6), (5000m, Build(), 0.65), (6000m, Build(), 0.7), (7000m, Build(), 0.8)];

        var findings = Plausibility.WorseBuilds("multistart", Purpose.Gaming, builds).ToList();

        Assert.All(findings, f => Assert.Equal(("worse_build_at_higher_budget", Plausibility.Violation), (f.Rule, f.Status)));
        Assert.Equal([4000m, 5000m], findings.Select(f => f.Budget));
    }

    [Fact]
    public void WorseBuild_CountsFilledSlotsBeforeTheObjective()
    {
        var two = Build(Cpu(), Gpu());
        var one = Build(Cpu());

        var f = Assert.Single(Plausibility.WorseBuilds("multistart", Purpose.Gaming, [(3000m, two, 0.5), (4000m, one, 0.9)]));
        Assert.Equal(("worse_build_at_higher_budget", 4000m), (f.Rule, f.Budget));
        Assert.Empty(Plausibility.WorseBuilds("multistart", Purpose.Gaming, [(3000m, one, 0.9), (4000m, two, 0.5)]));
    }

    [Fact]
    public void WorseBuild_IgnoresLastBitNoise_AndPrintsASmallGap()
    {
        Assert.Empty(Plausibility.WorseBuilds("multistart", Purpose.Gaming, [(3000m, Build(), 0.1 + 0.2), (4000m, Build(), 0.3)]));

        var f = Assert.Single(Plausibility.WorseBuilds("multistart", Purpose.Gaming, [(3000m, Build(), 0.3), (4000m, Build(), 0.299999998)]));
        Assert.Equal(("0.299999998", "0.300000000"), (f.Value, f.Threshold));
    }

    [Fact]
    public void MonotonicGpu_PassesWhenScoresNeverDrop_AndSkipsMissingParts()
    {
        var scorer = new FixedScorer(new() { ["A"] = 0.5, ["B"] = 0.7 });
        var gpu = (string n) => Build(ComponentBuilder.New(Category.Gpu, n));

        Assert.Empty(Plausibility.WeakerParts("exact", Purpose.Gaming, [(3000m, gpu("A")), (4000m, Build()), (5000m, gpu("B"))], scorer));
    }

    [Fact]
    public void MonotonicGpu_Reports_ADrop()
    {
        var scorer = new FixedScorer(new() { ["A"] = 0.7, ["B"] = 0.5 });
        var gpu = (string n) => Build(ComponentBuilder.New(Category.Gpu, n));

        var f = Assert.Single(Plausibility.WeakerParts("exact", Purpose.Work, [(5000m, gpu("B")), (3000m, gpu("A"))], scorer));
        Assert.Equal(("gpu_weaker_at_higher_budget", Plausibility.Report), (f.Rule, f.Status));
    }

    [Theory]
    [InlineData(960, 6000, false)]
    [InlineData(480, 3000, false)]
    [InlineData(512, 6000, true)]
    [InlineData(256, 3000, true)]
    public void GamingSsdCapacity_UsesTheBudgetTierWithTolerance(int gb, int budget, bool violation)
    {
        var findings = Check(Build(Ssd(gb)), Purpose.Gaming, budget, "gaming_ssd_capacity");

        Assert.Equal(violation, findings.Count == 1);
    }

    [Fact]
    public void GamingSsdCapacity_SkipsOtherPurposesAndMissingSpec()
    {
        Assert.Empty(Check(Build(Ssd(256)), Purpose.Office, 6000, "gaming_ssd_capacity"));
        Assert.Empty(Check(Build(ComponentBuilder.New(Category.Ssd, "SSD")), Purpose.Gaming, 6000, "gaming_ssd_capacity"));
    }

    [Fact]
    public void RamCapacity_PassesAt32_FailsAt16_ForEveryPurpose()
    {
        foreach (var purpose in Enum.GetValues<Purpose>())
        {
            Assert.Empty(Check(Build(Ram(32, 2)), purpose, 10000, "ram_capacity"));
            Assert.Single(Check(Build(Ram(16, 2)), purpose, 10000, "ram_capacity"));
            Assert.Empty(Check(Build(Ram(16, 2)), purpose, 9999, "ram_capacity"));
        }
    }

    [Fact]
    public void GamingRamDualChannel_PassesWithTwoModules_FailsWithOne()
    {
        Assert.Empty(Check(Build(Ram(16, 2)), Purpose.Gaming, 4000, "gaming_ram_dual_channel"));
        Assert.Single(Check(Build(Ram(16, 1)), Purpose.Gaming, 4000, "gaming_ram_dual_channel"));
        Assert.Empty(Check(Build(Ram(16, 1)), Purpose.Gaming, 3999, "gaming_ram_dual_channel"));
    }

    [Fact]
    public void GamingCpuGpuShare_PassesAtHalf_FailsBelow()
    {
        var rest = ComponentBuilder.New(Category.Case, "Case").Price(3000);
        Assert.Empty(Check(Build(Cpu(price: 1500), Gpu(1500), rest), Purpose.Gaming, 9000, "gaming_cpu_gpu_share"));
        Assert.Single(Check(Build(Cpu(price: 1000), Gpu(1000), rest), Purpose.Gaming, 9000, "gaming_cpu_gpu_share"));
    }

    [Fact]
    public void RamShare_PassesAtAQuarter()
    {
        var rest = ComponentBuilder.New(Category.Case, "Case").Price(3000);
        Assert.Empty(Check(Build(Ram(64, 2, 1000), rest), Purpose.Office, 9000, "ram_share"));
    }

    [Theory]
    [InlineData(Purpose.Gaming, 32, Plausibility.Report)]
    [InlineData(Purpose.Gaming, 64, Plausibility.Violation)]
    [InlineData(Purpose.Office, 32, Plausibility.Report)]
    [InlineData(Purpose.Office, 64, Plausibility.Violation)]
    [InlineData(Purpose.Work, 64, Plausibility.Report)]
    [InlineData(Purpose.Work, 128, Plausibility.Violation)]
    public void RamShare_AboveAQuarter_IsAViolationOnlyForAKitAboveEnough(Purpose purpose, int gb, string status)
    {
        var rest = ComponentBuilder.New(Category.Case, "Case").Price(3000);
        Assert.Equal(status, Assert.Single(Check(Build(Ram(gb, 2, 1500), rest), purpose, 9000, "ram_share")).Status);
    }

    [Fact]
    public void GamingApuWithDgpu_FlagsGSuffixRyzenNextToAGpu()
    {
        Assert.Empty(Check(Build(Cpu("AMD Ryzen 5 7600"), Gpu()), Purpose.Gaming, 9000, "gaming_apu_with_dgpu"));
        Assert.Empty(Check(Build(Cpu("AMD Ryzen 5 5600G")), Purpose.Gaming, 9000, "gaming_apu_with_dgpu"));
        Assert.Empty(Check(Build(Cpu("AMD Ryzen 5 5600G"), Gpu()), Purpose.Office, 9000, "gaming_apu_with_dgpu"));
        Assert.Single(Check(Build(Cpu("AMD Ryzen 5 5600G"), Gpu()), Purpose.Gaming, 9000, "gaming_apu_with_dgpu"));
    }

    private static BuildProblem Problem(Purpose purpose, decimal budget, Category category, params Component[] candidates) =>
        new(new Dictionary<Category, IReadOnlyList<Component>> { [category] = candidates }, TestConfig.Recommendation.Profiles[purpose], purpose, budget);

    private static List<Finding> CheckWith(BuildContext build, Purpose purpose, decimal budget, string rule, BuildProblem problem, FixedScorer scorer) =>
        Plausibility.Check(build, purpose, budget, Compat, CatalogPsus, true, problem, scorer).Where(f => f.Rule == rule).ToList();

    [Fact]
    public void UnspentBudget_IsAViolation_AboveTenPercent_WhenNoProblemProvesAnExemption()
    {
        var build = Build(Cpu(price: 1000));

        var f = Assert.Single(Check(build, Purpose.Work, 1200, "unspent_budget"));
        Assert.Equal(Plausibility.Violation, f.Status);
        Assert.Empty(Check(build, Purpose.Work, 1100, "unspent_budget"));
    }

    [Fact]
    public void UnspentBudget_IsExempt_WhenNoSingleSlotUpgradeFits_AndAViolationWhenOneDoes()
    {
        var scorer = new FixedScorer(new() { ["cur"] = 0.5, ["better"] = 0.9, ["worse"] = 0.2 });
        var cur = ComponentBuilder.New(Category.Cpu, "cur").Price(1000);
        Component Cand(string name, decimal price) => ComponentBuilder.New(Category.Cpu, name).Price(price);
        var build = Build(cur);

        var fits = CheckWith(build, Purpose.Work, 1200, "unspent_budget", Problem(Purpose.Work, 1200, Category.Cpu, cur, Cand("better", 1200), Cand("worse", 900)), scorer);
        var tooDear = CheckWith(build, Purpose.Work, 1200, "unspent_budget", Problem(Purpose.Work, 1200, Category.Cpu, cur, Cand("better", 1201), Cand("worse", 900)), scorer);

        Assert.Equal(Plausibility.Violation, Assert.Single(fits).Status);
        Assert.Equal(Plausibility.Exempt, Assert.Single(tooDear).Status);
    }

    [Fact]
    public void UnspentBudget_UpgradeMustBeCompatibleWithTheRestOfTheBuild()
    {
        var scorer = new FixedScorer(new() { ["cur"] = 0.5, ["am4"] = 0.9 });
        var cur = ComponentBuilder.New(Category.Cpu, "cur").Price(1000).Spec("Socket", "AM5");
        var board = ComponentBuilder.New(Category.Motherboard, "board").Price(100).Spec("Socket", "AM5");
        var am4 = ComponentBuilder.New(Category.Cpu, "am4").Price(1100).Spec("Socket", "AM4");

        var f = CheckWith(Build(cur, board), Purpose.Work, 1400, "unspent_budget", Problem(Purpose.Work, 1400, Category.Cpu, cur, am4), scorer);

        Assert.Equal(Plausibility.Exempt, Assert.Single(f).Status);
    }

    [Fact]
    public void UnspentBudget_AnEmptySlotWithAFittingCandidate_IsAnUpgrade()
    {
        var scorer = new FixedScorer(new() { ["gpu"] = 0.3 });
        var gpu = ComponentBuilder.New(Category.Gpu, "gpu").Price(150);

        var f = CheckWith(Build(Cpu(price: 1000)), Purpose.Work, 1200, "unspent_budget", Problem(Purpose.Work, 1200, Category.Gpu, gpu), scorer);

        Assert.Equal(Plausibility.Violation, Assert.Single(f).Status);
    }

    [Fact]
    public void WorkGpuCheapest_FlagsTheCheapestCandidate_FromEightThousand_ForWorkOnly()
    {
        var scorer = new FixedScorer([]);
        var cheap = ComponentBuilder.New(Category.Gpu, "cheap").Price(300);
        var dear = ComponentBuilder.New(Category.Gpu, "dear").Price(900);
        var problem = Problem(Purpose.Work, 8000, Category.Gpu, cheap, dear);

        Assert.Single(CheckWith(Build(cheap), Purpose.Work, 8000, "work_gpu_cheapest", problem, scorer));
        Assert.Empty(CheckWith(Build(dear), Purpose.Work, 8000, "work_gpu_cheapest", problem, scorer));
        Assert.Empty(CheckWith(Build(cheap), Purpose.Work, 7999, "work_gpu_cheapest", problem, scorer));
        Assert.Empty(CheckWith(Build(cheap), Purpose.Gaming, 8000, "work_gpu_cheapest", problem, scorer));
        Assert.Empty(Check(Build(cheap), Purpose.Work, 8000, "work_gpu_cheapest"));
    }

    private static Component Air(int height) => ComponentBuilder.New(Category.Cooler, "air").Spec("WaterCooled", "False").Spec("Height", height.ToString());
    private static Component Aio(int radiator) => ComponentBuilder.New(Category.Cooler, "aio").Spec("WaterCooled", "True").Spec("RadiatorSize", radiator.ToString());
    private static Component CpuTdp(int tdp) => ComponentBuilder.New(Category.Cpu, "cpu").Spec("TDP", tdp.ToString());

    [Theory]
    [InlineData(99, 1)]
    [InlineData(100, 2)]
    [InlineData(149, 2)]
    [InlineData(150, 3)]
    public void CoolerClass_Air_UsesHeightBounds(int height, int expected) =>
        Assert.Equal(expected, Plausibility.CoolerClass(Air(height)));

    [Theory]
    [InlineData(120, 3)]
    [InlineData(240, 4)]
    [InlineData(280, 4)]
    [InlineData(360, 5)]
    public void CoolerClass_Water_UsesRadiatorBounds(int radiator, int expected) =>
        Assert.Equal(expected, Plausibility.CoolerClass(Aio(radiator)));

    [Fact]
    public void CoolerClass_IsNull_WhenTheNeededSpecIsMissing()
    {
        Assert.Null(Plausibility.CoolerClass(ComponentBuilder.New(Category.Cooler, "x").Spec("WaterCooled", "False")));
        Assert.Null(Plausibility.CoolerClass(ComponentBuilder.New(Category.Cooler, "x").Spec("WaterCooled", "True")));
    }

    [Fact]
    public void CoolerVsTdp_FlagsAWeakCooler_AndSkipsMissingSpecs()
    {
        Assert.Single(Check(Build(CpuTdp(250), Air(136)), Purpose.Gaming, 9000, "cooler_vs_tdp"));
        Assert.Empty(Check(Build(CpuTdp(250), Aio(360)), Purpose.Gaming, 9000, "cooler_vs_tdp"));
        Assert.Single(Check(Build(CpuTdp(250), Air(160)), Purpose.Office, 9000, "cooler_vs_tdp"));
        Assert.Single(Check(Build(CpuTdp(150), Air(99)), Purpose.Work, 9000, "cooler_vs_tdp"));
        Assert.Empty(Check(Build(CpuTdp(149), Air(99)), Purpose.Work, 9000, "cooler_vs_tdp"));
        Assert.Empty(Check(Build(CpuTdp(250), ComponentBuilder.New(Category.Cooler, "x")), Purpose.Gaming, 9000, "cooler_vs_tdp"));
        Assert.Empty(Check(Build(ComponentBuilder.New(Category.Cpu, "cpu"), Air(50)), Purpose.Gaming, 9000, "cooler_vs_tdp"));
    }

    [Fact]
    public void ShareRules_AreSkipped_OnAnIncompleteBuild()
    {
        var rest = ComponentBuilder.New(Category.Case, "Case").Price(3000);
        var build = Build(Cpu(price: 1000), Gpu(1000), Ram(64, 2, 3000), rest);

        var findings = Plausibility.Check(build, Purpose.Gaming, 9000, Compat, CatalogPsus, complete: false).Select(f => f.Rule).ToList();

        Assert.DoesNotContain("gaming_cpu_gpu_share", findings);
        Assert.DoesNotContain("ram_share", findings);
        Assert.Contains("unspent_budget", findings);
        var whenComplete = Plausibility.Check(build, Purpose.Gaming, 9000, Compat, CatalogPsus).Select(f => f.Rule).ToList();
        Assert.Contains("gaming_cpu_gpu_share", whenComplete);
        Assert.Contains("ram_share", whenComplete);
    }

    [Fact]
    public void MonotonicRefProven_IsFalse_WhenEitherBuildTimedOut()
    {
        var scorer = new FixedScorer(new() { ["A"] = 0.7, ["B"] = 0.5 });
        var gpu = (string n) => Build(ComponentBuilder.New(Category.Gpu, n));
        (decimal, BuildContext)[] builds = [(3000m, gpu("A")), (5000m, gpu("B"))];

        Assert.Equal("false", Assert.Single(Plausibility.WeakerParts("exact", Purpose.Work, builds, scorer, new HashSet<decimal> { 3000m })).RefProven);
        Assert.Equal("true", Assert.Single(Plausibility.WeakerParts("exact", Purpose.Work, builds, scorer, new HashSet<decimal>())).RefProven);
        Assert.Equal("", Assert.Single(Plausibility.WeakerParts("multistart", Purpose.Work, builds, scorer)).RefProven);
    }

    [Fact]
    public void Finding_CsvQuotesTextAndUsesInvariantNumbers()
    {
        var f = new Finding("exact", Purpose.Gaming, 5000m, "r", "violation", "A, \"B\"", "0.5", ">= 1", "d", "false");

        Assert.Equal("exact,Gaming,5000,r,violation,\"A, \"\"B\"\"\",0.5,\">= 1\",\"d\",false", f.ToCsv());
    }

    [Fact]
    public void Sanity_RunsBothSolversOverTheGivenBudgets()
    {
        var result = new EvaluationHarness(CatalogFactory.FullCoherentCatalog(), TestConfig.Recommendation, TestConfig.Objective,
            TestConfig.Compatibility, TestConfig.ExactSolver, new TestBenchmarks(), TestConfig.Scoring, TestConfig.Tasks).Sanity([9000m, 12000m]);

        Assert.Equal(2 * 2 * 2, result.BuildsChecked);
        Assert.Equal(177, EvaluationHarness.GridBudgets.Length);
        Assert.Equal(25000m, EvaluationHarness.GridBudgets[^1]);
        Assert.All(result.Findings, f => Assert.Contains(f.Solver, Plausibility.Solvers));
    }
}
