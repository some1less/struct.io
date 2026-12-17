using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace Struct.Evaluation;

/// <summary>One harness run kept in its own folder with what it ran on, so every number stays reproducible.</summary>
public sealed class RunArchive
{
    public const string HistoryHeader =
        "run,finished,commit,dirty,catalog_rows,catalog_sha256,multistart_mean_pct,multistart_min_pct,multistart_min_cell,live_violations";

    private readonly string _repoRoot;
    private readonly Dictionary<string, object?> _manifest;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public string Dir { get; }

    private RunArchive(string repoRoot, string dir, Dictionary<string, object?> manifest)
    {
        _repoRoot = repoRoot;
        Dir = dir;
        _manifest = manifest;
    }

    /// <summary>Creates the run folder (default data/eval/runs/&lt;local time&gt;) and copies the catalog and settings into it.
    /// Refuses a folder that already holds files, so no run is ever overwritten, and any folder outside the gitignored
    /// data/, because the run copies the private catalog into it.</summary>
    public static RunArchive Start(string repoRoot, string catalogPath, string? outputDir, IEnumerable<string> args)
    {
        var started = DateTimeOffset.Now;
        var dir = Path.GetFullPath(outputDir ?? Path.Combine("data", "eval", "runs", started.ToString("yyyy-MM-dd_HHmmss")), repoRoot);
        var dataDir = Path.GetFullPath("data", repoRoot) + Path.DirectorySeparatorChar;
        if (!dir.StartsWith(dataDir, StringComparison.Ordinal))
            throw new InvalidOperationException($"Output folder {dir} is outside {dataDir}; the run copies the catalog, which must never reach git.");
        if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any())
            throw new InvalidOperationException($"Output folder {dir} is not empty; a run never overwrites another run.");
        Directory.CreateDirectory(dir);

        // Read the tree state before copying anything; data/ is gitignored, so the run folder itself never counts.
        var commit = Git(repoRoot, "rev-parse", "HEAD")?.Trim();
        var status = Git(repoRoot, "status", "--porcelain");
        var dirty = status is null ? (bool?)null : status.Length > 0;
        string? patch = null;
        if (dirty == true)
        {
            string[] plain = ["--binary", "--no-color", "--no-ext-diff", "--src-prefix=a/", "--dst-prefix=b/"];
            var tracked = Git(repoRoot, ["diff", "HEAD", .. plain]);
            // New files are not in `git diff HEAD`; add each as a new-file diff so the patch rebuilds the tree.
            var untracked = (Git(repoRoot, "ls-files", "-z", "--others", "--exclude-standard") ?? "").Split('\0', StringSplitOptions.RemoveEmptyEntries);
            var added = untracked.Select(f => Git(repoRoot, ["diff", .. plain, "--no-index", "--", "/dev/null", f], allowExit1: true)).ToList();
            patch = tracked is null || added.Any(a => a is null) ? "incomplete" : "complete";
            File.WriteAllText(Path.Combine(dir, "changes.patch"), tracked + string.Concat(added));
        }

        var catalog = Path.GetFullPath(catalogPath, repoRoot);
        var bytes = File.ReadAllBytes(catalog);
        File.Copy(catalog, Path.Combine(dir, "clean_database.json"));
        File.Copy(Path.Combine(repoRoot, "src", "Struct.API", "appsettings.json"), Path.Combine(dir, "appsettings.json"));

        var manifest = new Dictionary<string, object?>
        {
            ["started"] = started.ToString("O"),
            ["finished"] = null,
            ["commit"] = commit,
            ["branch"] = Git(repoRoot, "rev-parse", "--abbrev-ref", "HEAD")?.Trim(),
            ["dirty"] = dirty,
            ["patch"] = patch,
            ["args"] = args.ToArray(),
            ["catalog"] = catalogPath,
            ["catalog_rows"] = JsonDocument.Parse(bytes).RootElement.GetArrayLength(),
            ["catalog_sha256"] = Convert.ToHexStringLower(SHA256.HashData(bytes)),
            ["dotnet"] = Environment.Version.ToString(),
        };
        var run = new RunArchive(repoRoot, dir, manifest);
        run.WriteManifest();
        return run;
    }

    /// <summary>Marks the run finished and appends its headline numbers to data/eval/history.csv.</summary>
    public void Finish()
    {
        _manifest["finished"] = DateTimeOffset.Now.ToString("O");
        _manifest["seconds"] = Math.Round(_clock.Elapsed.TotalSeconds, 1);
        WriteManifest();

        var history = Path.Combine(_repoRoot, "data", "eval", "history.csv");
        Directory.CreateDirectory(Path.GetDirectoryName(history)!);
        if (!File.Exists(history)) File.WriteAllText(history, HistoryHeader + Environment.NewLine);
        File.AppendAllText(history, HistoryRow() + Environment.NewLine);
        Console.WriteLine($"run kept in {Dir}; summary appended to {history}");
    }

    private string HistoryRow()
    {
        var (mean, min, minCell) = MultistartSummary(File.ReadLines(Path.Combine(Dir, "grid.csv")));
        var violations = LiveViolations(File.ReadLines(Path.Combine(Dir, "sanity.csv")));
        var commit = _manifest["commit"] as string ?? "";
        return string.Join(',', Path.GetFileName(Dir), _manifest["finished"], commit[..Math.Min(8, commit.Length)],
            (_manifest["dirty"] as bool?)?.ToString().ToLowerInvariant(), _manifest["catalog_rows"], _manifest["catalog_sha256"], mean, min, minCell, violations);
    }

    // grid.csv: budget,purpose,solver,topk,lambda,objective,pct_of_optimal,... (part names are quoted and come later).
    public static (string Mean, string Min, string MinCell) MultistartSummary(IEnumerable<string> gridLines)
    {
        var cells = gridLines.Skip(1).Select(l => l.Split(',', 8))
            .Where(c => c[2] == "multistart" && c[6].Length > 0)
            .Select(c => (Cell: $"{c[1]} {c[0]}", Pct: double.Parse(c[6], CultureInfo.InvariantCulture))).ToList();
        if (cells.Count == 0) return ("", "", "");
        var worst = cells.MinBy(c => c.Pct);
        return (cells.Average(c => c.Pct).ToString("0.00", CultureInfo.InvariantCulture),
            worst.Pct.ToString("0.00", CultureInfo.InvariantCulture), worst.Cell);
    }

    // sanity.csv: solver,purpose,budget,rule,status,...; the live solver is multistart.
    public static string LiveViolations(IEnumerable<string> sanityLines) =>
        string.Join(';', sanityLines.Skip(1).Select(l => l.Split(',', 6))
            .Where(c => c[0] == "multistart" && c[4] == "violation")
            .GroupBy(c => c[3]).OrderBy(g => g.Key).Select(g => $"{g.Key}={g.Count()}"));

    private void WriteManifest() =>
        File.WriteAllText(Path.Combine(Dir, "run.json"), JsonSerializer.Serialize(_manifest, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));

    /// <summary>Raw stdout of a git command, or null when git is missing or fails (the run still goes on).</summary>
    private static string? Git(string repoRoot, params string[] arguments) => Git(repoRoot, arguments, allowExit1: false);

    private static string? Git(string repoRoot, string[] arguments, bool allowExit1)
    {
        try
        {
            using var git = Process.Start(new ProcessStartInfo("git", arguments) { WorkingDirectory = repoRoot, RedirectStandardOutput = true })!;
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
