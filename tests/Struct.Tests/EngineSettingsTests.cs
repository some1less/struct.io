using Microsoft.Extensions.Configuration;
using Struct.BLL.Core;
using Struct.BLL.Core.Recommendation.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class EngineSettingsTests
{
    [Fact]
    public void ShippedProfiles_CoverEveryPurpose_WithWeightsSummingToOne()
    {
        var profiles = TestConfig.Recommendation.Profiles;
        foreach (var purpose in Enum.GetValues<Purpose>())
            Assert.Equal(1.0, profiles[purpose].Weights.Values.Sum(), precision: 9);
    }

    [Fact]
    public void ShippedProfiles_FillEveryWeightedCategoryExactlyOnce()
    {
        foreach (var profile in TestConfig.Recommendation.Profiles.Values)
            Assert.Equal(profile.Weights.Keys.Order(), profile.Sequence.Order());
    }

    [Fact]
    public void ExactSolver_ShippedSettings_PassValidation()
    {
        var shipped = TestConfig.ExactSolver;

        Assert.Same(shipped, shipped.Validated());
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(-1, 20)]
    [InlineData(10, 0)]
    public void ExactSolver_RejectsANonPositiveTimeLimitOrTopK(int seconds, int topK)
    {
        var settings = TestConfig.ExactSolver with { TimeLimit = TimeSpan.FromSeconds(seconds), TopKPerCategory = topK };

        Assert.Throws<InvalidOperationException>(() => settings.Validated());
    }

    [Fact]
    public void Compatibility_ShippedSettings_PassValidation()
    {
        var shipped = TestConfig.Compatibility;

        Assert.Same(shipped, shipped.Validated());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.99)]
    public void Compatibility_RejectsAPsuMaxRatioBelowOne(double ratio) =>
        Assert.Throws<InvalidOperationException>(() => (TestConfig.Compatibility with { PsuMaxRatio = ratio }).Validated());

    [Fact]
    public void Compatibility_CoolerTable_BindsIntKeysFromJson_UnderStrictBinding() =>
        Assert.Equal(new Dictionary<int, int> { [150] = 3, [250] = 4 }, TestConfig.Compatibility.CoolerMinClassByTdp);

    [Fact]
    public void Compatibility_RejectsAMissingOrInvalidCoolerTable()
    {
        var shipped = TestConfig.Compatibility;
        Assert.Throws<InvalidOperationException>(() => (shipped with { CoolerMinClassByTdp = new() }).Validated());
        Assert.Throws<InvalidOperationException>(() => (shipped with { CoolerMinClassByTdp = new() { [0] = 3 } }).Validated());
        Assert.Throws<InvalidOperationException>(() => (shipped with { CoolerMinClassByTdp = new() { [150] = 0 } }).Validated());
        Assert.Throws<InvalidOperationException>(() => (shipped with { CoolerMinClassByTdp = new() { [150] = 6 } }).Validated());
    }

    [Fact]
    public void SlotBudgetTolerance_ComesFromSettings()
    {
        // Greedy alone: local search fills what the slot caps leave empty.
        var greedy = Engines.Greedy(TestConfig.Recommendation with { SlotBudgetTolerance = 0m });

        var solution = greedy.Solve(Engines.Problem(CatalogFactory.FullCoherentCatalog(), 12000m));

        Assert.Equal(8, solution.FailedSlots.Count);
    }

    [Theory]
    [InlineData("Gold", PsuEfficiency.Gold)]
    [InlineData("gold", PsuEfficiency.Gold)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void PsuFloor_BindsATierName_OrNoFloor(string? tier, PsuEfficiency? expected) =>
        Assert.Equal(expected, BindPsuFloor(tier).MinPsuEfficiency);

    [Fact]
    public void PsuFloor_FailsWhileBinding_OnAMisspelledTier() =>
        Assert.Throws<InvalidOperationException>(() => BindPsuFloor("Bronz"));

    private static PartFloorSettings BindPsuFloor(string? tier) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Floors:MinPsuEfficiency"] = tier, ["Floors:MinRamModules"] = "2" })
            .Build().GetSection("Floors").Get<PartFloorSettings>(o => o.ErrorOnUnknownConfiguration = true)!;
}
