using System.Globalization;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation.Games;

/// <summary>The games of games.csv, in file order.</summary>
public class GameCatalog
{
    public const string FileName = "games.csv";

    public IReadOnlyList<Game> All { get; }

    private GameCatalog(IReadOnlyList<Game> games) => All = games;

    public Game Get(string id) => All.First(g => g.Id == id);

    public static GameCatalog FromCsv(string path, IBenchmarkProvider benchmarks)
    {
        InvalidDataException Bad(string what) => new($"Games table '{Path.GetFullPath(path)}': {what}");

        if (!File.Exists(path)) throw Bad("the file is missing.");
        var lines = File.ReadAllLines(path);
        var header = BenchmarkScores.SplitCsv(lines.FirstOrDefault()?.TrimStart('\uFEFF') ?? "");

        var games = new List<Game>();
        foreach (var line in lines.Skip(1).Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            var fields = BenchmarkScores.SplitCsv(line);
            string Field(string column)
            {
                var i = Array.IndexOf(header, column);
                return i >= 0 && i < fields.Length
                    ? fields[i].Trim()
                    : throw Bad($"column '{column}' is missing in the header or in the row '{line}'.");
            }

            var id = Field("id");
            double Number(string column, bool optional = true)
            {
                var text = Field(column);
                if (optional && text.Length == 0) return 0;
                return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
                    ? value
                    : throw Bad($"'{text}' is not a number ({column} of '{id}').");
            }

            // The publisher may name several models: the weakest one is the minimum.
            double Weakest(string column, Category category, BenchmarkMetric metric) =>
                Field(column).Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(model => benchmarks.Ratio(new Component { Name = model, Brand = "", Category = category, TechnicalSpecs = new() }, metric)
                                     ?? throw Bad($"PassMark does not know '{model}' ({column} of '{id}')."))
                    .DefaultIfEmpty(0).Min();

            if (id.Length == 0) throw Bad($"a row has no id: '{line}'.");
            if (games.Any(g => g.Id == id)) throw Bad($"duplicate id '{id}'.");
            games.Add(new Game(id, Field("game"), Number("gpu_gain", optional: false),
                Weakest("cpu_models", Category.Cpu, BenchmarkMetric.CpuMultiThread),
                Weakest("gpu_models", Category.Gpu, BenchmarkMetric.Gpu),
                Number("min_threads"), Number("min_vram_gb"), Number("min_ram_gb"), Number("min_storage_gb")));
        }

        return new GameCatalog(games);
    }
}
