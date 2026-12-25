using System.Text.RegularExpressions;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Recommendation.Tasks;

/// <summary>The catalog has no graphics spec, so it is read from the vendor's naming, by socket.</summary>
public static class CpuGraphics
{
    // The letters after the model number: "i5-14400F" gives F, "9950X3D2" gives X3D2; the G of "G7400" is in front.
    private static readonly Regex ModelSuffix = new(@"\d{3,}([A-Za-z0-9]*)", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public static bool Has(Component cpu)
    {
        var model = ModelSuffix.Match(cpu.Name);
        if (!model.Success) return false;
        var suffix = model.Groups[1].Value;
        return SpecReader.GetString(cpu.TechnicalSpecs, Spec.Socket)?.Replace(" ", "").ToUpperInvariant() switch
        {
            "AM5" or "LGA1700" or "LGA1851" => !suffix.Contains('F', StringComparison.OrdinalIgnoreCase),
            "AM4" => suffix.Contains('G', StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }
}
