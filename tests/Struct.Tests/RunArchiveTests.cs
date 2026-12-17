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
    public void MultistartSummary_AveragesOnlyScoredMultistartCells()
    {
        string[] grid =
        [
            "budget,purpose,solver,topk,lambda,objective,pct_of_optimal,price",
            "4000,Gaming,multistart,,0.5,0.3,71.72,3950",
            "6000,Work,multistart,,0.5,0.5,95.00,5900",
            "8000,Work,multistart,,0.5,0.5,,7900",
            "4000,Gaming,greedy,,0.5,0.1,10.00,2000",
        ];

        Assert.Equal(("83.36", "71.72", "Gaming 4000"), RunArchive.MultistartSummary(grid));
    }

    [Fact]
    public void LiveViolations_CountsOnlyMultistartViolations_PerRule()
    {
        string[] sanity =
        [
            "solver,purpose,budget,rule,status,part",
            "multistart,Gaming,3000,gaming_ssd_capacity,violation,\"SSD, 256GB\"",
            "multistart,Gaming,3500,gaming_ssd_capacity,violation,x",
            "multistart,Office,3000,psu_oversized,exempt,x",
            "exact,Gaming,3000,psu_oversized,violation,x",
            "multistart,Work,4000,ram_share,violation,x",
        ];

        Assert.Equal("gaming_ssd_capacity=2;ram_share=1", RunArchive.LiveViolations(sanity));
    }
}
