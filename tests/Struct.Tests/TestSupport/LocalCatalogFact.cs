namespace Struct.Tests.TestSupport;

/// <summary>A fact over the real catalog: data/ is the author's dataset and stays out of git, so CI skips it.</summary>
public sealed class LocalCatalogFactAttribute : FactAttribute
{
    public LocalCatalogFactAttribute()
    {
        if (!File.Exists(Path.Combine(RepoRoot(), "data", "clean_database.json")))
            Skip = "needs the local catalog data/clean_database.json";
    }

    public static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Struct.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate repo root (Struct.sln).");
    }
}
