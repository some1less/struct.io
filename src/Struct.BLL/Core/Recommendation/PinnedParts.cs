using Struct.BLL.Core.Compatibility;
using Struct.DAL.Models;
using Struct.DAL.Repositories.Interfaces;

namespace Struct.BLL.Core.Recommendation;

internal static class PinnedParts
{
    /// <summary>The parts of the ids, which must exist, have a price, take one slot each and fit together.</summary>
    public static async Task<List<Component>> LoadAsync(IComponentRepository repository, ICompatibilityEngine compatibility,
        IEnumerable<int> ids)
    {
        var pinned = new List<Component>();
        var build = new BuildContext();
        foreach (var id in ids.Distinct())
        {
            var part = await repository.GetByIdAsync(id)
                       ?? throw new InvalidPinnedPartsException($"Pinned component {id} does not exist.");
            if (part.Price <= 0)
                throw new InvalidPinnedPartsException($"Pinned part {part.Name} has no valid price.");
            if (build[part.Category] != null)
                throw new InvalidPinnedPartsException($"Two pinned parts compete for the {BuildContext.SlotOf(part.Category)} slot.");
            build.Assign(part);
            pinned.Add(part);
        }

        // Only the whole set: a part of it can fail on its own (without the CPU the power check assumes 65 W).
        // Any pinned part will do as the candidate, it is already in the build.
        if (pinned.Count > 0 && compatibility.CheckCompatibility(build, pinned[0]) is { IsCompatible: false } check)
            throw new InvalidPinnedPartsException($"Pinned parts are not compatible: {string.Join(" ", check.Violations)}");

        return pinned;
    }
}
