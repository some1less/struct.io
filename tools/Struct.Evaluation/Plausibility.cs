using System.Globalization;
using System.Text.RegularExpressions;
using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Scoring;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;

namespace Struct.Evaluation;

/// <summary>
/// One domain rule. <see cref="Threshold"/> has the unit of the rule (see <see cref="Description"/>). Where <see cref="MinBudget"/>
/// is set the rule applies from that budget up, or, when <see cref="FallbackThreshold"/> is set, uses that value below it.
/// <see cref="Tolerance"/> scales the threshold for minimum-style rules.
/// </summary>
public sealed record PlausibilityRule(string Name, string Description, Purpose[] Purposes, decimal MinBudget = 0,
    double Threshold = 0, double? FallbackThreshold = null, double Tolerance = 1, string? Pattern = null)
{
    public bool AppliesTo(Purpose purpose, decimal budget) =>
        Purposes.Contains(purpose) && (budget >= MinBudget || FallbackThreshold != null);

    public double ThresholdAt(decimal budget) => budget >= MinBudget ? Threshold : FallbackThreshold!.Value;
}

public sealed record Finding(string Solver, Purpose Purpose, decimal Budget, string Rule, string Status, string Part,
    string Value, string Threshold, string Detail, string RefProven = "")
{
    public const string Header = "solver,purpose,budget,rule,status,part,value,threshold,detail,ref_proven";

    public string ToCsv() => string.Create(CultureInfo.InvariantCulture,
        $"{Solver},{Purpose},{Budget},{Rule},{Status},{Quote(Part)},{Value},{Quote(Threshold)},{Quote(Detail)},{RefProven}");

    private static string Quote(string s) => $"\"{s.Replace("\"", "\"\"")}\"";
}

public sealed record SanityResult(IReadOnlyList<Finding> Findings, int BuildsChecked, int Unproven = 0);

public static class Plausibility
{
    public static readonly string[] Solvers = ["multistart", "exact"];

    public const string Violation = "violation", Exempt = "exempt", Report = "report";

    private static readonly Purpose[] All = Enum.GetValues<Purpose>();
    private static readonly Purpose[] Gaming = [Purpose.Gaming];
    private static readonly Purpose[] Work = [Purpose.Work];

    public static readonly IReadOnlyList<PlausibilityRule> Rules =
    [
        new("psu_oversized", "PSU wattage above 2 x the engine's required watts (exempt when no catalog PSU fits in [required, 2 x required])",
            All, Threshold: 2),
        new("worse_build_at_higher_budget", "one row per budget whose build ranks below the best build at any lower budget by (filled slots, objective), same solver and purpose: that cheaper build still fits, so the search missed it", All),
        new("cpu_weaker_at_higher_budget", "report: CPU score below the one a budget step below (same solver and purpose); a fair trade when the whole build gains", All),
        new("gpu_weaker_at_higher_budget", "report: GPU score below the one a budget step below (same solver and purpose); a fair trade when the whole build gains", All),
        // Vendors sell 960 and 480 GB drives as 1 TB and 500 GB class.
        new("gaming_ssd_capacity", "Gaming SSD capacity in GB: 1000 from 5000 zl, 500 below", Gaming, MinBudget: 5000,
            Threshold: 1000, FallbackThreshold: 500, Tolerance: 0.95),
        new("ram_capacity", "RAM capacity in GB from 10000 zl", All, MinBudget: 10000, Threshold: 32),
        new("gaming_ram_dual_channel", "Gaming RAM module count from 4000 zl", Gaming, MinBudget: 4000, Threshold: 2),
        new("gaming_cpu_gpu_share", "Gaming CPU + GPU price as a share of the build price", Gaming, Threshold: 0.50),
        new("ram_share", "RAM price as a share of the build price; a violation for a kit above what is enough for the purpose (32 GB, Work 64 GB), else a report", All, Threshold: 0.25),
        new("gaming_apu_with_dgpu", "Gaming build with an AMD APU (name pattern) and a discrete GPU", Gaming,
            Pattern: @"Ryzen \d \d{4}G"),
        new("unspent_budget", "share of the budget left unspent (exempt when no single-slot upgrade fits the leftover; an upgrade is a higher part score, even when the objective would not take it)", All, Threshold: 0.10),
        new("work_gpu_cheapest", "Work GPU is not the cheapest GPU among the candidates from 8000 zl", Work, MinBudget: 8000),
        new("cooler_vs_tdp", "cooler class (air: height mm, water: radiator mm) against the CPU TDP in W; a missing spec skips the rule", All),
    ];

    // Own values, independent of the engine's.
    private static double RamEnoughGb(Purpose purpose) => purpose == Purpose.Work ? 64 : 32;

    // Own thresholds, independent of the engine: CPU TDP >= key needs a cooler of class >= value.
    private static readonly (double Tdp, int MinClass)[] CoolerMinClassByTdp = [(250, 4), (150, 3)];

    /// <summary>Water-cooled: radiator 360 mm and up is class 5, 240 mm and up class 4, else 3. Air: height under 100 mm is class 1, under 150 mm class 2, else 3. Null when the needed spec is missing.</summary>
    public static int? CoolerClass(Component cooler)
    {
        bool water = SpecReader.GetString(cooler.TechnicalSpecs, Spec.WaterCooled)?.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) == true;
        return water
            ? Number(cooler, Spec.RadiatorSize) switch { null => null, >= 360 => 5, >= 240 => 4, _ => 3 }
            : Number(cooler, Spec.Height) switch { null => null, < 100 => 1, < 150 => 2, _ => 3 };
    }

    public static PlausibilityRule RuleNamed(string name) => Rules.Single(r => r.Name == name);

    /// <summary>Per-build rules. Missing spec or missing part skips the rule, as in the engines.</summary>
    public static IEnumerable<Finding> Check(BuildContext build, Purpose purpose, decimal budget,
        ICompatibilityEngine compatibility, IReadOnlyCollection<double> catalogPsuWatts, bool complete = true,
        BuildProblem? problem = null, IPerformanceScorer? scorer = null)
    {
        Finding Make(PlausibilityRule r, string status, string part, string value, string threshold, string detail = "") =>
            new("", purpose, budget, r.Name, status, part, value, threshold, detail);
        static string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

        decimal total = build.Components.Sum(c => c.Price);

        var psuRule = RuleNamed("psu_oversized");
        var power = psuRule.AppliesTo(purpose, budget) ? compatibility.Power(build) : null;
        if (power is { PsuWatts: > 0 } && power.PsuWatts > psuRule.Threshold * power.RequiredWatts)
        {
            double max = psuRule.Threshold * power.RequiredWatts;
            bool fits = catalogPsuWatts.Any(w => w >= power.RequiredWatts && w <= max);
            yield return Make(psuRule, fits ? Violation : Exempt, build.Psu!.Name, N(power.PsuWatts), $"<= {N(max)}",
                $"required {N(Math.Ceiling(power.RequiredWatts))} W{(fits ? "" : "; no catalog PSU in range")}");
        }

        var ssdRule = RuleNamed("gaming_ssd_capacity");
        if (ssdRule.AppliesTo(purpose, budget) && build[Category.Ssd] is { Category: Category.Ssd } ssd
            && Number(ssd, Spec.Capacity) is { } capacity)
        {
            double min = ssdRule.ThresholdAt(budget);
            if (capacity < min * ssdRule.Tolerance)
                yield return Make(ssdRule, Violation, ssd.Name, N(capacity), $">= {N(min)} (x{N(ssdRule.Tolerance)})");
        }

        var ramRule = RuleNamed("ram_capacity");
        if (ramRule.AppliesTo(purpose, budget) && build.Ram is { } ram && Number(ram, Spec.Capacity) is { } ramGb
            && ramGb < ramRule.Threshold)
            yield return Make(ramRule, Violation, ram.Name, N(ramGb), $">= {N(ramRule.Threshold)}");

        var channelRule = RuleNamed("gaming_ram_dual_channel");
        if (channelRule.AppliesTo(purpose, budget) && build.Ram is { } kit && Number(kit, Spec.Modules) is { } modules
            && modules < channelRule.Threshold)
            yield return Make(channelRule, Violation, kit.Name, N(modules), $">= {N(channelRule.Threshold)}");

        var shareRule = RuleNamed("gaming_cpu_gpu_share");
        if (shareRule.AppliesTo(purpose, budget) && complete && build.Cpu is { } cpu && build.Gpu is { } gpu && total > 0)
        {
            double share = (double)((cpu.Price + gpu.Price) / total);
            if (share < shareRule.Threshold)
                yield return Make(shareRule, Violation, $"{cpu.Name} + {gpu.Name}", N(share), $">= {N(shareRule.Threshold)}");
        }

        var ramShareRule = RuleNamed("ram_share");
        if (ramShareRule.AppliesTo(purpose, budget) && complete && build.Ram is { } kitPrice && total > 0)
        {
            double share = (double)(kitPrice.Price / total);
            if (share > ramShareRule.Threshold)
                yield return Make(ramShareRule, Number(kitPrice, Spec.Capacity) > RamEnoughGb(purpose) ? Violation : Report, kitPrice.Name, N(share), $"<= {N(ramShareRule.Threshold)}");
        }

        var apuRule = RuleNamed("gaming_apu_with_dgpu");
        if (apuRule.AppliesTo(purpose, budget) && build.Cpu is { } apu && build.Gpu != null
            && Regex.IsMatch(apu.Name, apuRule.Pattern!, RegexOptions.None, TimeSpan.FromSeconds(1)))
            yield return Make(apuRule, Violation, apu.Name, "APU", $"no match /{apuRule.Pattern}/", $"with {build.Gpu.Name}");

        var unspentRule = RuleNamed("unspent_budget");
        if (unspentRule.AppliesTo(purpose, budget) && budget > 0)
        {
            double unspent = (double)((budget - total) / budget);
            if (unspent > unspentRule.Threshold)
            {
                // Without a problem the exemption cannot be proven, so the finding stands.
                bool exempt = problem != null && scorer != null && !UpgradeFits(build, budget - total, purpose, problem, scorer, compatibility);
                yield return Make(unspentRule, exempt ? Exempt : Violation, "", N(unspent), $"<= {N(unspentRule.Threshold)}",
                    exempt ? "no single-slot upgrade fits the leftover" : "");
            }
        }

        var cheapRule = RuleNamed("work_gpu_cheapest");
        if (cheapRule.AppliesTo(purpose, budget) && build.Gpu is { } workGpu && problem?.Candidates.GetValueOrDefault(Category.Gpu) is { Count: > 0 } gpus)
        {
            decimal cheapest = gpus.Min(g => g.Price);
            if (workGpu.Price <= cheapest)
                yield return Make(cheapRule, Violation, workGpu.Name, N((double)workGpu.Price), $"> {N((double)cheapest)}");
        }

        var coolerRule = RuleNamed("cooler_vs_tdp");
        if (coolerRule.AppliesTo(purpose, budget) && build.Cooler is { } cooler && build.Cpu is { } coolerCpu
            && Number(coolerCpu, Spec.Tdp) is { } tdp && CoolerClass(cooler) is { } coolerClass)
        {
            int min = CoolerMinClassByTdp.Where(t => tdp >= t.Tdp).Select(t => t.MinClass).FirstOrDefault();
            if (coolerClass < min)
                yield return Make(coolerRule, Violation, cooler.Name, N(coolerClass), $">= {N(min)}", $"CPU TDP {N(tdp)} W");
        }
    }

    // A better part in one slot (empty slots count as the worst), compatible with the rest, within the price plus the leftover.
    private static bool UpgradeFits(BuildContext build, decimal leftover, Purpose purpose, BuildProblem problem,
        IPerformanceScorer scorer, ICompatibilityEngine compatibility)
    {
        foreach (var (category, candidates) in problem.Candidates)
        {
            var current = build[category];
            double currentScore = current == null ? -1 : scorer.CalculateScore(current, purpose);
            decimal limit = (current?.Price ?? 0) + leftover;
            BuildContext? rest = null;
            foreach (var candidate in candidates)
            {
                if (candidate.Price > limit || scorer.CalculateScore(candidate, purpose) <= currentScore) continue;
                rest ??= Without(build, category);
                if (compatibility.CheckCompatibility(rest, candidate).IsCompatible) return true;
            }
        }
        return false;
    }

    private static BuildContext Without(BuildContext build, Category slot)
    {
        var rest = new BuildContext();
        foreach (var part in build.Components)
            if (BuildContext.SlotOf(part.Category) != BuildContext.SlotOf(slot)) rest.Assign(part);
        return rest;
    }

    /// <summary>A violation when a build ranks below the best build at any lower budget by (filled slots, objective).
    /// Takes one solver's builds for one purpose, in any budget order.</summary>
    public static IEnumerable<Finding> WorseBuilds(string solver, Purpose purpose,
        IEnumerable<(decimal Budget, BuildContext Build, double Objective)> builds, IReadOnlySet<decimal>? unprovenBudgets = null)
    {
        static string N(double v) => v.ToString("F9", CultureInfo.InvariantCulture);
        (int Filled, double Objective, decimal Budget)? best = null;
        foreach (var (budget, build, objective) in builds.OrderBy(b => b.Budget))
        {
            // Rounded: the same scores summed in another order differ in the last bits.
            var rank = (Filled: build.Components.Count(), Objective: Math.Round(objective, 9));
            if (best is { } b && rank.CompareTo((b.Filled, b.Objective)) < 0)
                yield return new Finding(solver, purpose, budget, "worse_build_at_higher_budget", Violation, "", N(objective), N(b.Objective),
                    $"{rank.Filled} slots; best at budget {b.Budget}: {b.Filled} slots", Proven(unprovenBudgets, budget, b.Budget));
            else best = (rank.Filled, rank.Objective, budget);
        }
    }

    /// <summary>Reports a CPU or GPU that scores below the one a budget step below, once per fall.
    /// Takes one solver's builds for one purpose, in any budget order.</summary>
    public static IEnumerable<Finding> WeakerParts(string solver, Purpose purpose,
        IEnumerable<(decimal Budget, BuildContext Build)> builds, IPerformanceScorer scorer, IReadOnlySet<decimal>? unprovenBudgets = null)
    {
        var ordered = builds.OrderBy(b => b.Budget).ToList();
        static string N(double v) => v.ToString("F4", CultureInfo.InvariantCulture);
        foreach (var (name, category) in new[] { ("cpu_weaker_at_higher_budget", Category.Cpu), ("gpu_weaker_at_higher_budget", Category.Gpu) })
        {
            (double Score, decimal Budget, string Part)? below = null;
            foreach (var (budget, build) in ordered)
            {
                if (build[category] is not { } part) continue;
                double score = scorer.CalculateScore(part, purpose);
                if (below is { } b && score < b.Score)
                    yield return new Finding(solver, purpose, budget, name, Report, part.Name, N(score), N(b.Score),
                        $"at budget {b.Budget}: {b.Part}", Proven(unprovenBudgets, budget, b.Budget));
                below = (score, budget, part.Name);
            }
        }
    }

    // Empty for a solver with no time limit.
    private static string Proven(IReadOnlySet<decimal>? unproven, decimal a, decimal b) =>
        unproven == null ? "" : (!unproven.Contains(a) && !unproven.Contains(b)).ToString().ToLowerInvariant();

    public static string Summary(SanityResult result)
    {
        var lines = new List<string> { $"sanity: {result.BuildsChecked} builds checked" };
        foreach (var rule in Rules)
            foreach (var solver in Solvers)
            {
                var mine = result.Findings.Where(f => f.Rule == rule.Name && f.Solver == solver).ToList();
                int Count(string status) => mine.Count(f => f.Status == status);
                lines.Add($"  {rule.Name,-30} {solver,-10} violations={Count(Violation)} exempt={Count(Exempt)} report={Count(Report)}");
            }
        lines.Add($"  exact builds timed out (unproven): {result.Unproven}");
        return string.Join(Environment.NewLine, lines);
    }

    private static double? Number(Component part, string key)
    {
        double value = SpecReader.GetNumber(part.TechnicalSpecs, key, double.NaN);
        return double.IsNaN(value) ? null : value;
    }
}
