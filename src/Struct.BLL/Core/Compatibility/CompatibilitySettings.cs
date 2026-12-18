namespace Struct.BLL.Core.Compatibility;

/// <summary>Required PSU wattage = (CPU TDP + GPU TDP + PsuBaseLoadWatts) × PsuHeadroom.</summary>
public record CompatibilitySettings
{
    public double PsuBaseLoadWatts { get; init; }
    public double PsuHeadroom { get; init; }
    /// <summary>Solvers reject a PSU above this multiple of the required watts (see <see cref="ICompatibilityEngine.PsuOversized"/>).</summary>
    public double PsuMaxRatio { get; init; }

    /// <summary>CPU TDP in W (key) → minimum cooler class (value, 1..5); the highest key at or below the TDP applies.</summary>
    public Dictionary<int, int> CoolerMinClassByTdp { get; init; } = new();

    /// <summary>Fails at startup on a ratio below 1 (a missing key binds to 0: no PSU could fit), or on a missing or invalid cooler table.</summary>
    public CompatibilitySettings Validated()
    {
        if (!(PsuMaxRatio >= 1)) throw new InvalidOperationException($"Engine:Compatibility needs PsuMaxRatio >= 1, got {PsuMaxRatio}.");
        if (CoolerMinClassByTdp.Count == 0) throw new InvalidOperationException("Engine:Compatibility needs CoolerMinClassByTdp.");
        foreach (var (tdp, minClass) in CoolerMinClassByTdp)
            if (tdp <= 0 || minClass is < 1 or > 5)
                throw new InvalidOperationException($"Engine:Compatibility CoolerMinClassByTdp needs TDP > 0 and class 1..5, got {tdp}: {minClass}.");
        return this;
    }
}
