using Struct.BLL.Core.Compatibility;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation;

internal static class SolverFit
{
    /// <summary>Compatible; a PSU candidate must also leave the build not oversized, unless the PSU is pinned (<paramref name="psuFloor"/> null). Other parts are never capped.</summary>
    public static bool Fits(this ICompatibilityEngine compat, BuildContext build, Component candidate, double? psuFloor)
    {
        if (!compat.CheckCompatibility(build, candidate).IsCompatible) return false;
        if (psuFloor is not { } floor || candidate.Category != Category.Psu) return true;
        var trial = build.Clone();
        trial.Assign(candidate);
        return !compat.PsuOversized(trial, floor);
    }
}
