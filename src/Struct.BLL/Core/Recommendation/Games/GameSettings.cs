using Struct.BLL.Core.Recommendation.Models;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation.Games;

public record GameSettings
{
    public double MinGpuWeight { get; init; }
    public double MaxGpuWeight { get; init; }
    public TimeSpan SolverTimeLimit { get; init; }

    public GameSettings Validated(RecommendationSettings recommendation)
    {
        var weights = recommendation.Profiles[Purpose.Gaming].Weights;
        var shared = weights[Category.Cpu] + weights[Category.Gpu];
        return MinGpuWeight > 0 && MinGpuWeight <= MaxGpuWeight && MaxGpuWeight < shared && SolverTimeLimit > TimeSpan.Zero
            ? this
            : throw new InvalidOperationException(
                $"Engine:Games needs 0 < MinGpuWeight <= MaxGpuWeight < {shared} (Gaming CPU + GPU) and a positive SolverTimeLimit, " +
                $"got {MinGpuWeight}, {MaxGpuWeight} and {SolverTimeLimit}.");
    }
}
