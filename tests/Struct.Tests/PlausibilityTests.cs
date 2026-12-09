using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.DAL.Models;
using Struct.Evaluation;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class PlausibilityTests
{
    private static readonly CompatibilityEngine Compat = new(TestConfig.Compatibility);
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
        Assert.Equal(10, Plausibility.Rules.Select(r => r.Name).Distinct().Count());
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
    public void MonotonicCpu_FlagsAWeakerPartAtAHigherBudget()
    {
        var scorer = new FixedScorer(new() { ["A"] = 0.5, ["B"] = 0.7, ["C"] = 0.6 });
        var cpu = (string n) => Build(ComponentBuilder.New(Category.Cpu, n));

        var findings = Plausibility.Monotonic("exact", Purpose.Gaming, [(3000m, cpu("A")), (4000m, cpu("B")), (5000m, cpu("C"))], scorer).ToList();

        var f = Assert.Single(findings);
        Assert.Equal(("cpu_weaker_at_higher_budget", 5000m, "C"), (f.Rule, f.Budget, f.Part));
        Assert.Contains("budget 4000: B", f.Detail);
    }

    [Fact]
    public void MonotonicGpu_PassesWhenScoresNeverDrop_AndSkipsMissingParts()
    {
        var scorer = new FixedScorer(new() { ["A"] = 0.5, ["B"] = 0.7 });
        var gpu = (string n) => Build(ComponentBuilder.New(Category.Gpu, n));

        Assert.Empty(Plausibility.Monotonic("exact", Purpose.Gaming, [(3000m, gpu("A")), (4000m, Build()), (5000m, gpu("B"))], scorer));
    }

    [Fact]
    public void MonotonicGpu_Fails_OnADrop()
    {
        var scorer = new FixedScorer(new() { ["A"] = 0.7, ["B"] = 0.5 });
        var gpu = (string n) => Build(ComponentBuilder.New(Category.Gpu, n));

        var f = Assert.Single(Plausibility.Monotonic("exact", Purpose.Work, [(5000m, gpu("B")), (3000m, gpu("A"))], scorer));
        Assert.Equal("gpu_weaker_at_higher_budget", f.Rule);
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
    public void GamingRamCapacity_PassesAt32_FailsAt16()
    {
        Assert.Empty(Check(Build(Ram(32, 2)), Purpose.Gaming, 10000, "gaming_ram_capacity"));
        Assert.Single(Check(Build(Ram(16, 2)), Purpose.Gaming, 10000, "gaming_ram_capacity"));
        Assert.Empty(Check(Build(Ram(16, 2)), Purpose.Gaming, 9999, "gaming_ram_capacity"));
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
    public void RamShare_PassesAtAQuarter_FailsAbove_ForEveryPurpose()
    {
        var rest = ComponentBuilder.New(Category.Case, "Case").Price(3000);
        Assert.Empty(Check(Build(Ram(32, 2, 1000), rest), Purpose.Office, 9000, "ram_share"));
        Assert.Single(Check(Build(Ram(32, 2, 1500), rest), Purpose.Office, 9000, "ram_share"));
    }

    [Fact]
    public void GamingApuWithDgpu_FlagsGSuffixRyzenNextToAGpu()
    {
        Assert.Empty(Check(Build(Cpu("AMD Ryzen 5 7600"), Gpu()), Purpose.Gaming, 9000, "gaming_apu_with_dgpu"));
        Assert.Empty(Check(Build(Cpu("AMD Ryzen 5 5600G")), Purpose.Gaming, 9000, "gaming_apu_with_dgpu"));
        Assert.Empty(Check(Build(Cpu("AMD Ryzen 5 5600G"), Gpu()), Purpose.Office, 9000, "gaming_apu_with_dgpu"));
        Assert.Single(Check(Build(Cpu("AMD Ryzen 5 5600G"), Gpu()), Purpose.Gaming, 9000, "gaming_apu_with_dgpu"));
    }

    [Fact]
    public void UnspentBudget_IsReportOnly_AboveTenPercent()
    {
        var build = Build(Cpu(price: 1000));

        var f = Assert.Single(Check(build, Purpose.Work, 1200, "unspent_budget"));
        Assert.Equal(Plausibility.Report, f.Status);
        Assert.Empty(Check(build, Purpose.Work, 1100, "unspent_budget"));
        Assert.DoesNotContain(Plausibility.Summary(new SanityResult([f with { Solver = "exact" }], 1)).Split('\n'),
            l => l.Contains("unspent_budget") && l.Contains("exact") && !l.Contains("violations=0"));
    }

    [Fact]
    public void ShareRules_AreSkipped_OnAnIncompleteBuild()
    {
        var rest = ComponentBuilder.New(Category.Case, "Case").Price(3000);
        var build = Build(Cpu(price: 1000), Gpu(1000), Ram(32, 2, 1500), rest);

        var findings = Plausibility.Check(build, Purpose.Gaming, 9000, Compat, CatalogPsus, complete: false).Select(f => f.Rule).ToList();

        Assert.DoesNotContain("gaming_cpu_gpu_share", findings);
        Assert.DoesNotContain("ram_share", findings);
        Assert.Contains("unspent_budget", findings);
        Assert.Contains("gaming_cpu_gpu_share", Plausibility.Check(build, Purpose.Gaming, 9000, Compat, CatalogPsus).Select(f => f.Rule));
    }

    [Fact]
    public void MonotonicRefProven_IsFalse_WhenEitherBuildTimedOut()
    {
        var scorer = new FixedScorer(new() { ["A"] = 0.7, ["B"] = 0.5 });
        var gpu = (string n) => Build(ComponentBuilder.New(Category.Gpu, n));
        (decimal, BuildContext)[] builds = [(3000m, gpu("A")), (5000m, gpu("B"))];

        Assert.Equal("false", Assert.Single(Plausibility.Monotonic("exact", Purpose.Work, builds, scorer, new HashSet<decimal> { 3000m })).RefProven);
        Assert.Equal("true", Assert.Single(Plausibility.Monotonic("exact", Purpose.Work, builds, scorer, new HashSet<decimal>())).RefProven);
        Assert.Equal("", Assert.Single(Plausibility.Monotonic("multistart", Purpose.Work, builds, scorer)).RefProven);
    }

    [Fact]
    public void Finding_CsvQuotesTextAndUsesInvariantNumbers()
    {
        var f = new Finding("exact", Purpose.Gaming, 5000m, "r", "violation", "A, \"B\"", "0.5", ">= 1", "d", "false");

        Assert.Equal("exact,Gaming,5000,r,violation,\"A, \"\"B\"\"\",0.5,\">= 1\",\"d\",false", f.ToCsv());
    }

    [Fact]
    public void Sanity_RunsBothSolversOverTheSanityBudgets()
    {
        var result = new EvaluationHarness(CatalogFactory.FullCoherentCatalog(), TestConfig.Recommendation, TestConfig.Objective,
            TestConfig.Compatibility, TestConfig.ExactSolver, new TestBenchmarks(), TestConfig.Scoring).Sanity([9000m, 12000m]);

        Assert.Equal(2 * 3 * 2, result.BuildsChecked);
        Assert.Contains(20000m, EvaluationHarness.SanityBudgets);
        Assert.All(result.Findings, f => Assert.Contains(f.Solver, Plausibility.Solvers));
    }
}
