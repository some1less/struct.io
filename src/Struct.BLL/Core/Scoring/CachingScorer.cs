using Struct.DAL.Models;

namespace Struct.BLL.Core.Scoring;

// Not thread-safe: meant to live for one request (registered Scoped).
public sealed class CachingScorer : IPerformanceScorer
{
    private readonly IPerformanceScorer _inner;
    private readonly Dictionary<(Component, Purpose), double> _scores = new();
    private readonly Dictionary<Component, ScoreSource> _sources = new();

    public CachingScorer(IPerformanceScorer inner) => _inner = inner;

    public double CalculateScore(Component component, Purpose purpose = Purpose.Gaming)
    {
        if (!_scores.TryGetValue((component, purpose), out var score))
            _scores[(component, purpose)] = score = _inner.CalculateScore(component, purpose);
        return score;
    }

    public ScoreSource SourceOf(Component component)
    {
        if (!_sources.TryGetValue(component, out var source))
            _sources[component] = source = _inner.SourceOf(component);
        return source;
    }
}
