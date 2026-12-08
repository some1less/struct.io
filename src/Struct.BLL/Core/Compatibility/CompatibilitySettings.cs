namespace Struct.BLL.Core.Compatibility;

/// <summary>Required PSU wattage = (CPU TDP + GPU TDP + PsuBaseLoadWatts) × PsuHeadroom.</summary>
public record CompatibilitySettings
{
    public double PsuBaseLoadWatts { get; init; }
    public double PsuHeadroom { get; init; }
    /// <summary>Solvers reject a PSU above this multiple of the required watts (see <see cref="ICompatibilityEngine.PsuOversized"/>).</summary>
    public double PsuMaxRatio { get; init; }

    /// <summary>Fails at startup on a ratio below 1 (a missing key binds to 0): no PSU could fit.</summary>
    public CompatibilitySettings Validated() => PsuMaxRatio >= 1
        ? this
        : throw new InvalidOperationException($"Engine:Compatibility needs PsuMaxRatio >= 1, got {PsuMaxRatio}.");
}
