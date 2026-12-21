namespace Struct.Tests.TestSupport;

/// <summary>A fact over the real catalog and PassMark tables: data/ stays out of git, so CI skips it.</summary>
public sealed class LocalCatalogFactAttribute : FactAttribute
{
    public LocalCatalogFactAttribute()
    {
        string[] needed = ["clean_database.json", "benchmarks/CPU_benchmark_v4.csv", "benchmarks/GPU_benchmarks_v7.csv"];
        if (needed.Any(f => !File.Exists(Path.Combine(RepoRoot(), "data", f))))
            Skip = "needs the local catalog data/clean_database.json and the PassMark tables in data/benchmarks";
    }

    public static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Struct.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate repo root (Struct.sln).");
    }
}
