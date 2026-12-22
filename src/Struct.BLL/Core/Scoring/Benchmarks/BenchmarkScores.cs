using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using Struct.DAL.Models;
using Struct.BLL.Core.Specs;

namespace Struct.BLL.Core.Scoring.Benchmarks;

/// <summary>
/// PassMark benchmark scores (CPU Mark + single-thread rating / G3D Mark) keyed by normalized model name.
/// Matches catalog components by name (CPU) or by chip and VRAM (GPU) and returns a 0..1 ratio for
/// <see cref="PerformanceScorer"/>. Unmatched components get null.
/// </summary>
public partial class BenchmarkScores : IBenchmarkProvider
{

    private readonly ConcurrentDictionary<(BenchmarkMetric, string, string?, string?), double?> _marks = new();
    private readonly Dictionary<string, double> _cpu;
    private readonly Dictionary<string, double> _cpuSingle;
    private readonly Dictionary<string, double> _gpu;
    private readonly string[] _cpuKeys; // normalized keys, longest first (for containment matching)
    private readonly string[] _cpuSingleKeys;
    private readonly string[] _gpuKeys;

    /// <param name="cpuMarks">Raw CPU name → CPU Mark.</param>
    /// <param name="gpuMarks">Raw GPU chip name → G3D Mark.</param>
    /// <param name="cpuSingleThreadMarks">Raw CPU name → single-thread rating.</param>
    /// <param name="fixedReferences">Divide by the <see cref="References"/> parts instead of the best matched part.</param>
    public BenchmarkScores(IReadOnlyDictionary<string, double> cpuMarks, IReadOnlyDictionary<string, double> gpuMarks,
        IReadOnlyDictionary<string, double>? cpuSingleThreadMarks = null, bool fixedReferences = false)
    {
        _cpu = BuildMap(cpuMarks);
        _cpuSingle = BuildMap(cpuSingleThreadMarks ?? new Dictionary<string, double>());
        _gpu = BuildMap(gpuMarks);
        _cpuKeys = _cpu.Keys.OrderByDescending(k => k.Length).ToArray();
        _cpuSingleKeys = _cpuSingle.Keys.OrderByDescending(k => k.Length).ToArray();
        _gpuKeys = _gpu.Keys.OrderByDescending(k => k.Length).ToArray();
        if (!fixedReferences) return;
        _cpuReference = ReferenceMark(_cpu, References.CpuMark);
        _cpuSingleReference = ReferenceMark(_cpuSingle, References.ThreadMark);
        _gpuReference = ReferenceMark(_gpu, References.G3dMark);
    }

    /// <summary>
    /// The part each PassMark column is divided by: the best catalog part on 26.11.2026, frozen so that a score
    /// does not move when the catalog gains or loses its top part.
    /// </summary>
    public static readonly (string CpuMark, string ThreadMark, string G3dMark) References =
        ("AMD Ryzen Threadripper PRO 9995WX", "Intel Core Ultra 9 285K", "GeForce RTX 5090");

    private readonly double? _cpuReference;
    private readonly double? _cpuSingleReference;
    private readonly double? _gpuReference;

    private static double ReferenceMark(Dictionary<string, double> map, string name) =>
        map.TryGetValue(Normalize(name), out var mark) && mark > 0
            ? mark
            : throw new InvalidOperationException($"Benchmark reference part '{name}' is missing from the PassMark snapshot.");

    private static Dictionary<string, double> BuildMap(IReadOnlyDictionary<string, double> raw)
    {
        var map = new Dictionary<string, double>();
        foreach (var (name, mark) in raw)
            map[Normalize(name)] = mark; // last write wins on normalization collisions
        return map;
    }

    /// <summary>lowercase, drop "@ x.xxGHz" clock suffix, strip (R)/(TM), collapse non-alphanumerics, drop "N-Core".</summary>
    public static string Normalize(string s)
    {
        s = s.ToLowerInvariant();
        int at = s.IndexOf('@');
        if (at >= 0) s = s[..at];
        s = s.Replace("(r)", " ").Replace("(tm)", " ").Replace("™", " ").Replace("®", " ");
        s = NonAlphanumeric().Replace(s, " ");
        // PassMark adds "24-Cores" and "Pentium Gold" where shops do not.
        s = CoreCount().Replace(s, " ").Replace("pentium gold", "pentium");
        return Whitespace().Replace(s, " ").Trim();
    }

    /// <summary>Returns the text inside the first parentheses (the GPU chip), else the whole name.</summary>
    public static string ExtractGpuChip(string name)
    {
        var m = Parenthesized().Match(name);
        return m.Success ? m.Groups[1].Value : name;
    }

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NonAlphanumeric();

    [GeneratedRegex("\\b\\d+ cores?\\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CoreCount();

    [GeneratedRegex("\\s+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Whitespace();

    [GeneratedRegex("\\(([^)]*)\\)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Parenthesized();

    public double? Ratio(Component component, BenchmarkMetric metric)
    {
        // Keyed by everything a match reads, so an edited part is looked up again.
        var key = (metric, component.Name,
            component.TechnicalSpecs?.GetValueOrDefault(Spec.Chipset), component.TechnicalSpecs?.GetValueOrDefault(Spec.Vram));
        var mark = _marks.GetOrAdd(key, _ => metric switch
        {
            BenchmarkMetric.CpuMultiThread => MatchMark(_cpu, _cpuKeys, component.Name),
            BenchmarkMetric.CpuSingleThread => MatchMark(_cpuSingle, _cpuSingleKeys, component.Name),
            _ => GpuMark(component)
        });
        var reference = metric switch
        {
            BenchmarkMetric.CpuMultiThread => _cpuReference ?? Max(_cpu),
            BenchmarkMetric.CpuSingleThread => _cpuSingleReference ?? Max(_cpuSingle),
            _ => _gpuReference ?? Max(_gpu)
        };
        // A part above the reference caps at 1: the scale stays fixed until the reference is moved on purpose.
        return mark.HasValue && reference > 0 ? Math.Min(mark.Value / reference, 1.0) : null;
    }

    private static double Max(Dictionary<string, double> map) => map.Count == 0 ? 0 : map.Values.Max();

    private double? GpuMark(Component c)
    {
        // New catalogs carry the chip in the Chipset spec (names are full board-partner strings
        // with no parentheses); older catalogs put it in parentheses in the name. Prefer the spec.
        if (c.TechnicalSpecs.TryGetValue(Spec.Chipset, out var chip) && !string.IsNullOrWhiteSpace(chip))
        {
            // PassMark lists the same chip per VRAM size (RTX 3050 6GB vs 8GB), so the size decides first.
            if (c.TechnicalSpecs.TryGetValue(Spec.Vram, out var vram) && int.TryParse(vram, out var gb))
            {
                var byVram = MatchMark(_gpu, _gpuKeys, $"{chip} {gb}GB");
                if (byVram.HasValue) return byVram;
            }
            var bySpec = MatchMark(_gpu, _gpuKeys, chip);
            if (bySpec.HasValue) return bySpec;
        }
        return MatchMark(_gpu, _gpuKeys, ExtractGpuChip(c.Name));
    }

    /// <summary>
    /// Looks a model up by exact normalized name, then by the longest benchmark key that appears as a
    /// whole-token substring of the query. Containment handles catalog names that carry extra marketing
    /// text, e.g. "AMD Ryzen 7 7800X3D 4.2 GHz 8-Core Processor" → key "AMD Ryzen 7 7800X3D".
    /// </summary>
    private static double? MatchMark(Dictionary<string, double> map, string[] keysByLengthDesc, string query)
    {
        var q = Normalize(query);
        if (q.Length == 0) return null;
        if (map.TryGetValue(q, out var exact)) return exact;

        var padded = " " + q + " ";
        foreach (var key in keysByLengthDesc)
            if (padded.Contains(" " + key + " "))
                return map[key];
        return null;
    }

    /// <summary>Loads the two PassMark CSVs from a folder, under the names scraper/fetch_benchmarks.py writes.</summary>
    public static BenchmarkScores FromDirectory(string directory) => FromCsvFiles(
        Path.Combine(directory, "CPU_benchmark_v4.csv"), Path.Combine(directory, "GPU_benchmarks_v7.csv"));

    /// <summary>Loads the two PassMark CSVs (cpuName,cpuMark,threadMark / gpuName,G3Dmark).</summary>
    public static BenchmarkScores FromCsvFiles(string cpuCsvPath, string gpuCsvPath)
    {
        return new BenchmarkScores(
            ReadCsv(cpuCsvPath, "cpuName", "cpuMark"),
            ReadCsv(gpuCsvPath, "gpuName", "G3Dmark"),
            ReadCsv(cpuCsvPath, "cpuName", "threadMark"),
            fixedReferences: true);
    }

    // Without the tables every CPU and GPU scores 0, so a missing or unusable one stops the app.
    private static Dictionary<string, double> ReadCsv(string path, string nameColumn, string markColumn)
    {
        var result = new Dictionary<string, double>();
        var lines = File.Exists(path) ? File.ReadLines(path) : [];
        int nameIdx = -1, markIdx = -1;

        foreach (var line in lines)
        {
            if (nameIdx < 0)
            {
                var columns = SplitCsv(line.TrimStart('\uFEFF'));
                nameIdx = Array.FindIndex(columns, h => h.Equals(nameColumn, StringComparison.OrdinalIgnoreCase));
                markIdx = Array.FindIndex(columns, h => h.Equals(markColumn, StringComparison.OrdinalIgnoreCase));
                if (nameIdx < 0 || markIdx < 0) break;
                continue;
            }
            var fields = SplitCsv(line);
            if (fields.Length <= Math.Max(nameIdx, markIdx)) continue;
            if (double.TryParse(fields[markIdx], NumberStyles.Any, CultureInfo.InvariantCulture, out var mark) && mark > 0)
                result[fields[nameIdx]] = mark;
        }

        if (result.Count == 0)
            throw new InvalidDataException(
                $"PassMark table '{Path.GetFullPath(path)}' is missing or has no usable '{markColumn}' rows. " +
                "The data is not in the repository because PassMark's terms do not allow publishing it. " +
                "Create it with scraper/fetch_benchmarks.py, or point Seeding:BenchmarksPath at a folder that has it.");
        return result;
    }

    // Minimal CSV split that respects double-quoted fields (values may contain commas).
    private static string[] SplitCsv(string line)
    {
        var fields = new List<string>();
        var current = new System.Text.StringBuilder();
        bool inQuotes = false;
        foreach (var ch in line)
        {
            if (ch == '"') inQuotes = !inQuotes;
            else if (ch == ',' && !inQuotes) { fields.Add(current.ToString()); current.Clear(); }
            else current.Append(ch);
        }
        fields.Add(current.ToString());
        return fields.ToArray();
    }
}
