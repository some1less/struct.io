using System.Text.Json.Serialization;

namespace Struct.BLL.Core.Scoring;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ScoreSource { Benchmark, Heuristic }
