using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Struct.BLL.Core;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.Evaluation;

namespace Struct.Tests;

public class RunArchiveTests
{
    [Fact]
    public void Start_RefusesAFolderThatHoldsFiles_AndLeavesItUntouched()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        var dir = Path.Combine(root, "data", "eval", "runs", "old");
        Directory.CreateDirectory(dir);
        var kept = Path.Combine(dir, "grid.csv");
        File.WriteAllText(kept, "old run");

        var e = Assert.Throws<InvalidOperationException>(() => RunArchive.Start(root, "missing.json", dir, []));
        Assert.Contains("not empty", e.Message);
        Assert.Equal(["grid.csv"], Directory.GetFiles(dir).Select(Path.GetFileName));
        Assert.Equal("old run", File.ReadAllText(kept));
    }

    [Fact]
    public void Start_RefusesAFolderOutsideData_BeforeWritingAnything()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        var dir = Path.Combine(root, "eval-out");

        var e = Assert.Throws<InvalidOperationException>(() => RunArchive.Start(root, "missing.json", "eval-out", []));
        Assert.Contains("outside", e.Message);
        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public void Start_KeepsThePassMarkTables_AndTheirHashes()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        var tables = Path.Combine(root, EvaluationSetup.DefaultBenchmarks);
        Directory.CreateDirectory(tables);
        Directory.CreateDirectory(Path.Combine(root, "src", "Struct.API"));
        File.WriteAllText(Path.Combine(root, "src", "Struct.API", "appsettings.json"), "{}");
        File.WriteAllText(Path.Combine(root, "data", "catalog.json"), "[]");
        File.WriteAllText(Path.Combine(tables, BenchmarkScores.CpuFile), "cpu table");
        File.WriteAllText(Path.Combine(tables, BenchmarkScores.GpuFile), "gpu table");

        var run = RunArchive.Start(root, "data/catalog.json", null, []);

        Assert.Equal("cpu table", File.ReadAllText(Path.Combine(run.Dir, BenchmarkScores.CpuFile)));
        Assert.Equal("gpu table", File.ReadAllText(Path.Combine(run.Dir, BenchmarkScores.GpuFile)));
        var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(run.Dir, "run.json"))).RootElement;
        static string Sha(string s) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
        Assert.Equal(Sha("cpu table"), manifest.GetProperty("cpu_benchmarks_sha256").GetString());
        Assert.Equal(Sha("gpu table"), manifest.GetProperty("gpu_benchmarks_sha256").GetString());
    }

    private static EvaluationRow Row(string solver, Purpose purpose, decimal budget, double? pct) =>
        new(budget, purpose, solver, null, 0.5, 0.3, pct, budget, true, 8, false, 1, "", "", true);

    private static Finding Hit(string solver, string rule, string status) => new(solver, Purpose.Gaming, 3000, rule, status, "", "", "", "", "");

    [Fact]
    public void MultistartSummary_AveragesOnlyScoredMultistartCells()
    {
        EvaluationRow[] grid =
        [
            Row("multistart", Purpose.Gaming, 4000, 71.72),
            Row("multistart", Purpose.Work, 6000, 95.00),
            Row("multistart", Purpose.Work, 8000, null),
            Row("greedy", Purpose.Gaming, 4000, 10.00),
        ];

        Assert.Equal(("83.36", "71.72", "Gaming 4000"), RunArchive.MultistartSummary(grid));
    }

    [Fact]
    public void LiveViolations_CountsOnlyMultistartViolations_PerRule()
    {
        Finding[] findings =
        [
            Hit("multistart", "gaming_ssd_capacity", "violation"),
            Hit("multistart", "gaming_ssd_capacity", "violation"),
            Hit("multistart", "psu_oversized", "exempt"),
            Hit("exact", "psu_oversized", "violation"),
            Hit("multistart", "ram_share", "violation"),
        ];

        Assert.Equal("gaming_ssd_capacity=2;ram_share=1", RunArchive.LiveViolations(findings));
    }
}
