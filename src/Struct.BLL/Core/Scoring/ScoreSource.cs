using System.Text.Json.Serialization;

namespace Struct.BLL.Core.Scoring;

/// <summary>None: no score (the PSU, or a CPU or GPU PassMark does not know).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ScoreSource { Benchmark, Heuristic, None }
