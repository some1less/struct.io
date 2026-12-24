using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;
using Struct.DAL.Repositories.Interfaces;

namespace Struct.BLL.Core.Recommendation.Games;

/// <summary>The published minimum requirements of a game, per part.</summary>
public static class GameMinimums
{
    public static bool Meets(Component part, Game game, IBenchmarkProvider benchmarks) => part.Category switch
    {
        Category.Cpu => Ratio(benchmarks, part, BenchmarkMetric.CpuMultiThread) >= game.CpuRatio && Number(part, Spec.Threads) >= game.MinThreads,
        Category.Gpu => Ratio(benchmarks, part, BenchmarkMetric.Gpu) >= game.GpuRatio && Number(part, Spec.Vram) >= game.MinVramGb,
        Category.Ram => Number(part, Spec.Capacity) >= game.MinRamGb,
        Category.Ssd or Category.Hdd => Number(part, Spec.Capacity) >= game.MinStorageGb,
        _ => true
    };

    /// <summary>Whether the game has a minimum for the slot, so that an empty slot misses it.</summary>
    public static bool Requires(Category category, Game game) => category switch
    {
        Category.Cpu => game.CpuRatio > 0 || game.MinThreads > 0,
        Category.Gpu => game.GpuRatio > 0 || game.MinVramGb > 0,
        Category.Ram => game.MinRamGb > 0,
        Category.Ssd => game.MinStorageGb > 0,
        _ => false
    };

    /// <summary>The repository without the parts that fail <paramref name="allowed"/>. Lookup by id is not filtered, so pinned parts stay.</summary>
    public static IComponentRepository Only(IComponentRepository repository, Func<Component, bool> allowed) =>
        new Filtered(repository, allowed);

    private static double Ratio(IBenchmarkProvider benchmarks, Component part, BenchmarkMetric metric) => benchmarks.Ratio(part, metric) ?? 0;

    private static double Number(Component part, string key) => SpecReader.GetNumber(part.TechnicalSpecs, key, 0);

    private sealed class Filtered(IComponentRepository inner, Func<Component, bool> allowed) : IComponentRepository
    {
        public async Task<IEnumerable<Component>> GetByCategoryAsync(Category category, int page, int pageSize) =>
            (await inner.GetByCategoryAsync(category, page, pageSize)).Where(allowed);

        public Task<Component?> GetByIdAsync(int id) => inner.GetByIdAsync(id);
        public Task<IEnumerable<Component>> GetPagedAsync(int page, int pageSize) => inner.GetPagedAsync(page, pageSize);
        public Task AddAsync(Component entity) => inner.AddAsync(entity);
        public void Update(Component entity) => inner.Update(entity);
        public void Delete(Component entity) => inner.Delete(entity);
        public Task SaveChangesAsync() => inner.SaveChangesAsync();
    }
}
