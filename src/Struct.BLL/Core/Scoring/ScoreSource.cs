using System.Text.Json.Serialization;

namespace Struct.BLL.Core.Scoring;

/// <summary>None: the category has no scorer (PSU).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ScoreSource { Benchmark, Heuristic, None }
