using Struct.DAL.Models;

namespace Struct.BLL.Core.Compatibility;

public interface ICompatibilityEngine
{
    CompatibilityResult CheckCompatibility(BuildContext currentBuild, Component candidate);

    /// <summary>The PSU's watts against what the build needs, headroom included; null when the PSU has no usable wattage.</summary>
    PowerFacts? Power(BuildContext build);

    /// <summary>True when the PSU is above PsuMaxRatio × required watts and above <paramref name="floorWatts"/> (the wattage of the cheapest PSU on offer).</summary>
    bool PsuOversized(BuildContext build, double floorWatts);
}