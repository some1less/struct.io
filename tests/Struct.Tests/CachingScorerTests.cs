using Struct.BLL.Core;
using Struct.BLL.Core.Scoring;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class CachingScorerTests
{
    private sealed class CountingScorer : IPerformanceScorer
    {
        public int Calls;

        public double CalculateScore(Component component, Purpose purpose = Purpose.Gaming)
        {
            Calls++;
            return component.Name.Length + (purpose == Purpose.Work ? 100 : 0);
        }

        public ScoreSource SourceOf(Component component)
        {
            Calls++;
            return component.Name == "Known" ? ScoreSource.Benchmark : ScoreSource.None;
        }
    }

    [Fact]
    public void SourceOf_ReturnsTheInnerSource_AndAsksOncePerPart()
    {
        var inner = new CountingScorer();
        var scorer = new CachingScorer(inner);
        Component unknown = ComponentBuilder.New(Category.Cpu, "Unknown");
        Component known = ComponentBuilder.New(Category.Cpu, "Known");

        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(ScoreSource.None, scorer.SourceOf(unknown));
            Assert.Equal(ScoreSource.Benchmark, scorer.SourceOf(known));
        }
        Assert.Equal(2, inner.Calls);
    }

    [Fact]
    public void RepeatedCalls_HitInnerScorerOnce()
    {
        var inner = new CountingScorer();
        var scorer = new CachingScorer(inner);
        Component cpu = ComponentBuilder.New(Category.Cpu, "Ryzen");

        double first = scorer.CalculateScore(cpu, Purpose.Gaming);
        double second = scorer.CalculateScore(cpu, Purpose.Gaming);

        Assert.Equal(first, second);
        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public void DifferentPurposes_AreCachedSeparately()
    {
        var inner = new CountingScorer();
        var scorer = new CachingScorer(inner);
        Component cpu = ComponentBuilder.New(Category.Cpu, "Ryzen");

        Assert.NotEqual(scorer.CalculateScore(cpu, Purpose.Gaming), scorer.CalculateScore(cpu, Purpose.Work));
        Assert.Equal(2, inner.Calls);
    }

    [Fact]
    public void DistinctComponentsWithSameId_AreNotConflated()
    {
        var scorer = new CachingScorer(new CountingScorer());
        Component a = ComponentBuilder.New(Category.Cpu, "A");
        Component b = ComponentBuilder.New(Category.Cpu, "Much longer name");

        Assert.NotEqual(scorer.CalculateScore(a), scorer.CalculateScore(b));
    }
}
