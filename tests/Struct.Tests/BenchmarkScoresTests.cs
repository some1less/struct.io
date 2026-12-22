using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class BenchmarkScoresTests
{
    [Fact]
    public void Normalize_StripsClockSuffix_Punctuation_AndCase()
    {
        Assert.Equal("intel core i9 10900k", BenchmarkScores.Normalize("Intel Core i9-10900K @ 3.70GHz"));
        Assert.Equal("amd ryzen 7 3700x", BenchmarkScores.Normalize("AMD Ryzen 7 3700X"));
    }

    [Fact]
    public void ExtractGpuChip_PullsParenthesisedChip_OrWholeName()
    {
        Assert.Equal("GeForce RTX 2080 SUPER", BenchmarkScores.ExtractGpuChip("Asus DUAL EVO OC (GeForce RTX 2080 SUPER)"));
        Assert.Equal("GeForce RTX 3090 Ti", BenchmarkScores.ExtractGpuChip("GeForce RTX 3090 Ti"));
    }

    [Fact]
    public void Ratio_IsMarkOverCategoryBest_WhenReferencesAreNotFixed_AndNullForUnmatched()
    {
        var cpuMarks = new Dictionary<string, double>
        {
            ["AMD Ryzen 9 5950X"] = 4000,
            ["Intel Core i5-10400 @ 2.90GHz"] = 1000
        };
        var gpuMarks = new Dictionary<string, double> { ["GeForce RTX 2080 SUPER"] = 2000 };
        var bench = new BenchmarkScores(cpuMarks, gpuMarks, cpuMarks);

        var strong = ComponentBuilder.New(Category.Cpu, "AMD Ryzen 9 5950X").Build();
        var weak = ComponentBuilder.New(Category.Cpu, "Intel Core i5-10400").Build();
        var gpu = ComponentBuilder.New(Category.Gpu, "MSI Gaming X (GeForce RTX 2080 SUPER)").Build();
        var unmatched = ComponentBuilder.New(Category.Cpu, "Some Exotic CPU").Build();

        Assert.Equal(1.0, bench.Ratio(strong, BenchmarkMetric.CpuMultiThread)!.Value, 6);
        Assert.Equal(1000.0 / 4000.0, bench.Ratio(weak, BenchmarkMetric.CpuMultiThread)!.Value, 6);
        Assert.Equal(1.0, bench.Ratio(gpu, BenchmarkMetric.Gpu)!.Value, 6);
        Assert.Null(bench.Ratio(unmatched, BenchmarkMetric.CpuMultiThread));
        Assert.Equal([strong, weak, gpu], new[] { strong, weak, gpu, unmatched }.Where(bench.Matches));
    }

    [Fact]
    public void FixedReferences_CapAPartAboveTheReferenceAtOne()
    {
        var cpu = new Dictionary<string, double> { [BenchmarkScores.References.CpuMark] = 1000, ["Future CPU"] = 1500 };
        var single = new Dictionary<string, double> { [BenchmarkScores.References.ThreadMark] = 10 };
        var gpu = new Dictionary<string, double> { [BenchmarkScores.References.G3dMark] = 100 };
        var part = ComponentBuilder.New(Category.Cpu, "Future CPU").Build();

        var bench = new BenchmarkScores(cpu, gpu, single, fixedReferences: true);

        Assert.Equal(1.0, bench.Ratio(part, BenchmarkMetric.CpuMultiThread));
    }

    [Fact]
    public void FixedReferences_FailLoudly_WhenTheSnapshotLacksAReferencePart()
    {
        var cpu = new Dictionary<string, double> { ["Some CPU"] = 1000 };

        Assert.Throws<InvalidOperationException>(() => new BenchmarkScores(cpu, cpu, cpu, fixedReferences: true));
    }

    [Fact]
    public void FromCsvFiles_ReadsThreadMark_AndDividesByTheFixedReferences()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var cpuCsv = Path.Combine(dir, "cpu.csv");
            var gpuCsv = Path.Combine(dir, "gpu.csv");
            // The reference parts are in the snapshot but not in the catalog: ratios divide by them, not by the catalog best.
            File.WriteAllText(cpuCsv, "cpuName,cpuMark,threadMark\nAMD Ryzen 9 5950X,400,300\nIntel Core i5-10400,100,400\n" +
                "AMD Ryzen Threadripper PRO 9995WX,800,200\nIntel Core Ultra 9 285K,600,500\n\"AMD Ryzen 5 1600, OEM\",200,\n");
            File.WriteAllText(gpuCsv, "gpuName,G3Dmark\nGeForce RTX 5090,400\n");
            var manyCores = ComponentBuilder.New(Category.Cpu, "AMD Ryzen 9 5950X").Build();
            var fastCore = ComponentBuilder.New(Category.Cpu, "Intel Core i5-10400").Build();

            var bench = BenchmarkScores.FromCsvFiles(cpuCsv, gpuCsv);

            Assert.Equal(400.0 / 800.0, bench.Ratio(manyCores, BenchmarkMetric.CpuMultiThread)!.Value, 6);
            Assert.Equal(300.0 / 500.0, bench.Ratio(manyCores, BenchmarkMetric.CpuSingleThread)!.Value, 6);
            Assert.Equal(400.0 / 500.0, bench.Ratio(fastCore, BenchmarkMetric.CpuSingleThread)!.Value, 6);
            var quoted = ComponentBuilder.New(Category.Cpu, "AMD Ryzen 5 1600, OEM").Build();
            Assert.Equal(200.0 / 800.0, bench.Ratio(quoted, BenchmarkMetric.CpuMultiThread)!.Value, 6);
            Assert.Null(bench.Ratio(quoted, BenchmarkMetric.CpuSingleThread));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData(null)]                                   // no file
    [InlineData("")]                                     // empty file
    [InlineData("cpuName,cpuMark,threadMark\n")]         // header only
    [InlineData("name,mark\nAMD Ryzen 9 5950X,400\n")]   // wrong columns
    [InlineData("cpuName,cpuMark,threadMark\nX,NA,\n")]  // no positive mark
    public void FromDirectory_FailsLoudly_NamingTheFileAndTheFix_WhenATableIsUnusable(string? content)
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            if (content != null) File.WriteAllText(Path.Combine(dir, "CPU_benchmark_v4.csv"), content);

            var error = Assert.Throws<InvalidDataException>(() => BenchmarkScores.FromDirectory(dir));

            Assert.Contains("CPU_benchmark_v4.csv", error.Message);
            Assert.Contains("PassMark's terms", error.Message);
            Assert.Contains("scraper/fetch_benchmarks.py", error.Message);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Ratio_MatchesCpu_ByContainment_PickingTheSpecificModelInAMarketingName()
    {
        // The SPECIFIC model must win (7800X3D, not the shorter 7700X).
        var cpuMarks = new Dictionary<string, double>
        {
            ["AMD Ryzen 7 7800X3D"] = 200,
            ["AMD Ryzen 7 7700X"] = 100
        };
        var bench = new BenchmarkScores(cpuMarks, new Dictionary<string, double>());

        var x3d = ComponentBuilder.New(Category.Cpu, "AMD Ryzen 7 7800X3D 4.2 GHz 8-Core Processor").Build();
        var x = ComponentBuilder.New(Category.Cpu, "AMD Ryzen 7 7700X 4.5 GHz 8-Core Processor").Build();

        Assert.Equal(1.0, bench.Ratio(x3d, BenchmarkMetric.CpuMultiThread)!.Value, 6);
        Assert.Equal(100.0 / 200.0, bench.Ratio(x, BenchmarkMetric.CpuMultiThread)!.Value, 6);
    }

    [Theory]
    [InlineData("AMD Ryzen Threadripper 9960X")]
    [InlineData("AMD Ryzen 5 5500F")]
    [InlineData("Intel Pentium G7400")]
    public void Ratio_MatchesCpu_WhenPassMarkAddsCoreCountOrGold(string catalogName)
    {
        var cpuMarks = new Dictionary<string, double>
        {
            ["AMD Ryzen Threadripper 9960X 24-Cores"] = 100,
            ["AMD Ryzen 5 5500F 6-Core"] = 100,
            ["Intel Pentium Gold G7400"] = 100
        };
        var bench = new BenchmarkScores(cpuMarks, new Dictionary<string, double>());

        Assert.Equal(1.0, bench.Ratio(ComponentBuilder.New(Category.Cpu, catalogName).Build(), BenchmarkMetric.CpuMultiThread));
    }

    [Fact]
    public void Ratio_MatchesGpu_ByChipsetSpec_WhenNameHasNoParentheses()
    {
        var gpuMarks = new Dictionary<string, double> { ["GeForce RTX 4070 SUPER"] = 100 };
        var bench = new BenchmarkScores(new Dictionary<string, double>(), gpuMarks);

        var gpu = ComponentBuilder.New(Category.Gpu, "Gigabyte WINDFORCE OC GeForce RTX 4070 SUPER 12 GB")
            .Spec("Chipset", "GeForce RTX 4070 SUPER").Spec("VRAM", "12").Build();

        Assert.Equal(1.0, bench.Ratio(gpu, BenchmarkMetric.Gpu)!.Value, 6);
    }

    [Theory]
    [InlineData("6", 100.0 / 200.0)]
    [InlineData("8", 1.0)]
    public void Ratio_MatchesGpu_ByVram_WhenPassMarkListsTheChipPerSize(string vram, double expected)
    {
        var gpuMarks = new Dictionary<string, double>
        {
            ["GeForce RTX 3050 6GB"] = 100,
            ["GeForce RTX 3050 8GB"] = 200
        };
        var bench = new BenchmarkScores(new Dictionary<string, double>(), gpuMarks);

        var gpu = ComponentBuilder.New(Category.Gpu, $"Vendor GeForce RTX 3050 {vram}GB")
            .Spec("Chipset", "GeForce RTX 3050").Spec("VRAM", vram).Build();

        Assert.Equal(expected, bench.Ratio(gpu, BenchmarkMetric.Gpu)!.Value, 6);
    }
}
