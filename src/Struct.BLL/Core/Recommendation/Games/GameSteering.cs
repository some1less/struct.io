using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation.Games;

/// <summary>Moves weight between CPU and GPU by how much the games gain from a stronger GPU. Their sum stays.</summary>
public static class GameSteering
{
    public static Dictionary<Category, double> Weights(IReadOnlyDictionary<Category, double> profile,
        IReadOnlyCollection<Game> games, GameSettings settings)
    {
        var gpu = games.Average(g => settings.MinGpuWeight
                                     + (settings.MaxGpuWeight - settings.MinGpuWeight) * Math.Clamp(g.GpuGain, 0, 1));
        return new Dictionary<Category, double>(profile)
        {
            [Category.Cpu] = profile[Category.Cpu] + profile[Category.Gpu] - gpu,
            [Category.Gpu] = gpu
        };
    }
}
