using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using Struct.BLL.Core.Scoring.Benchmarks;

namespace Struct.Evaluation;

/// <summary>One harness run kept in its own folder with what it ran on, so every number stays reproducible.</summary>
public sealed class RunArchive
{
    private const string HistoryHeader =
        "run,finished,commit,dirty,catalog_rows,catalog_sha256,multistart_mean_pct,multistart_min_pct,multistart_min_cell,live_violations";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private sealed record Manifest(string Started, string? Finished, string? Commit, string? Branch, bool? Dirty, string? Patch,
        string[] Args, string Catalog, int CatalogRows, string CatalogSha256, string CpuBenchmarksSha256, string GpuBenchmarksSha256, string Dotnet, double? Seconds = null);

    private readonly string _repoRoot;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private Manifest _manifest;

    public string Dir { get; }

    private RunArchive(string repoRoot, string dir, Manifest manifest)
    {
        _repoRoot = repoRoot;
        Dir = dir;
        _manifest = manifest;
    }

    /// <summary>Creates the run folder (default data/eval/runs/&lt;local time&gt;) and copies the catalog, PassMark tables and settings into it.
    /// Refuses a folder that already holds files, so no run is ever overwritten, and any folder outside the gitignored
    /// data/, because the run copies the private data into it.</summary>
    public static RunArchive Start(string repoRoot, string catalogPath, string? outputDir, IEnumerable<string> args)
    {
        var started = DateTimeOffset.Now;
        var dir = Path.GetFullPath(outputDir ?? Path.Combine("data", "eval", "runs", started.ToString("yyyy-MM-dd_HHmmss")), repoRoot);
        var dataDir = Path.GetFullPath("data", repoRoot) + Path.DirectorySeparatorChar;
        if (!dir.StartsWith(dataDir, StringComparison.Ordinal))
            throw new InvalidOperationException($"Output folder {dir} is outside {dataDir}; the run copies the private data, which must never reach git.");
        if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any())
            throw new InvalidOperationException($"Output folder {dir} is not empty; a run never overwrites another run.");
        Directory.CreateDirectory(dir);

        // Read the tree state before copying anything; data/ is gitignored, so the run folder itself never counts.
        var status = Git(repoRoot, ["status", "--porcelain"]);
        var dirty = status is null ? (bool?)null : status.Length > 0;
        string? patch = null;
        if (dirty == true)
        {
            string[] plain = ["--binary", "--no-color", "--no-ext-diff", "--src-prefix=a/", "--dst-prefix=b/"];
            var tracked = Git(repoRoot, ["diff", "HEAD", .. plain]);
            // New files are not in `git diff HEAD`; add each as a new-file diff so the patch rebuilds the tree.
            var untracked = (Git(repoRoot, ["ls-files", "-z", "--others", "--exclude-standard"]) ?? "").Split('\0', StringSplitOptions.RemoveEmptyEntries);
            var added = untracked.Select(f => Git(repoRoot, ["diff", .. plain, "--no-index", "--", "/dev/null", f], allowExit1: true)).ToList();
            patch = tracked is null || added.Any(a => a is null) ? "incomplete" : "complete";
            File.WriteAllText(Path.Combine(dir, "changes.patch"), tracked + string.Concat(added));
        }

        var catalog = Path.GetFullPath(catalogPath, repoRoot);
        var bytes = File.ReadAllBytes(catalog);
        File.Copy(catalog, Path.Combine(dir, "clean_database.json"));
        File.Copy(Path.Combine(repoRoot, "src", "Struct.API", "appsettings.json"), Path.Combine(dir, "appsettings.json"));
        string CopyTable(string file)
        {
            var copy = Path.Combine(dir, file);
            File.Copy(Path.Combine(repoRoot, EvaluationSetup.DefaultBenchmarks, file), copy);
            return Sha256(File.ReadAllBytes(copy));
        }

        var run = new RunArchive(repoRoot, dir, new Manifest(
            Started: started.ToString("O"), Finished: null,
            Commit: Git(repoRoot, ["rev-parse", "HEAD"])?.Trim(), Branch: Git(repoRoot, ["rev-parse", "--abbrev-ref", "HEAD"])?.Trim(),
            Dirty: dirty, Patch: patch, Args: args.ToArray(), Catalog: catalogPath,
            CatalogRows: JsonDocument.Parse(bytes).RootElement.GetArrayLength(),
            CatalogSha256: Sha256(bytes),
            CpuBenchmarksSha256: CopyTable(BenchmarkScores.CpuFile), GpuBenchmarksSha256: CopyTable(BenchmarkScores.GpuFile), Dotnet: Environment.Version.ToString()));
        run.WriteManifest();
        return run;
    }

    /// <summary>Marks the run finished and appends its headline numbers to data/eval/history.csv.</summary>
    public void Finish(IEnumerable<EvaluationRow> grid, SanityResult sanity)
    {
        _manifest = _manifest with { Finished = DateTimeOffset.Now.ToString("O"), Seconds = Math.Round(_clock.Elapsed.TotalSeconds, 1) };
        WriteManifest();

        var (mean, min, minCell) = MultistartSummary(grid);
        var commit = _manifest.Commit ?? "";
        var row = string.Join(',', Path.GetFileName(Dir), _manifest.Finished, commit[..Math.Min(8, commit.Length)],
            _manifest.Dirty?.ToString().ToLowerInvariant(), _manifest.CatalogRows, _manifest.CatalogSha256,
            mean, min, minCell, LiveViolations(sanity.Findings));

        var history = Path.Combine(_repoRoot, "data", "eval", "history.csv");
        Directory.CreateDirectory(Path.GetDirectoryName(history)!);
        if (!File.Exists(history)) File.WriteAllText(history, HistoryHeader + Environment.NewLine);
        File.AppendAllText(history, row + Environment.NewLine);
        Console.WriteLine($"run kept in {Dir}; summary appended to {history}");
    }

    public static (string Mean, string Min, string MinCell) MultistartSummary(IEnumerable<EvaluationRow> grid)
    {
        var cells = grid.Where(r => r.Solver == Plausibility.Solvers[0] && r.PctOfOptimal is not null).ToList();
        if (cells.Count == 0) return ("", "", "");
        var worst = cells.MinBy(r => r.PctOfOptimal)!;
        return (Pct(cells.Average(r => r.PctOfOptimal!.Value)), Pct(worst.PctOfOptimal!.Value), $"{worst.Purpose} {worst.Budget}");
    }

    public static string LiveViolations(IEnumerable<Finding> findings) =>
        string.Join(';', findings.Where(f => f.Solver == Plausibility.Solvers[0] && f.Status == Plausibility.Violation)
            .GroupBy(f => f.Rule).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}={g.Count()}"));

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static string Pct(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private void WriteManifest() => File.WriteAllText(Path.Combine(Dir, "run.json"), JsonSerializer.Serialize(_manifest, Json));

    /// <summary>Raw stdout of a git command, or null when git is missing or fails (the run still goes on).</summary>
    private static string? Git(string repoRoot, string[] arguments, bool allowExit1 = false)
    {
        try
        {
            using var git = Process.Start(new ProcessStartInfo("/usr/bin/git", arguments) { WorkingDirectory = repoRoot, RedirectStandardOutput = true })!;
            var output = git.StandardOutput.ReadToEnd();
            git.WaitForExit();
            // `diff --no-index` exits 1 when the files differ, which is the expected case.
            return git.ExitCode == 0 || (allowExit1 && git.ExitCode == 1) ? output : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
