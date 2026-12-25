namespace Struct.BLL.Core.Recommendation.Games;

/// <summary>One row of games.csv. CPU and GPU minimums are PassMark ratios; 0 means no minimum.</summary>
public record Game(string Id, string Name, double GpuGain, double CpuRatio, double GpuRatio,
    double MinThreads, double MinVramGb, double MinRamGb, double MinStorageGb);
