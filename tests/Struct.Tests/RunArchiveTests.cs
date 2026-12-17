using Struct.BLL.Core;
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
