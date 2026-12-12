using Struct.BLL.Core.Specs;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Scoring;

/// <summary>
/// Cooling class 0..5 from the WaterCooled, RadiatorSize and Height specs. Water: radiator at the class 5 bound is 5,
/// at the class 4 bound 4, smaller 0. Air: height under the class 2 bound is 1, under the class 3 bound 2, else 3.
/// A missing spec gives 0, which the rules treat as unknown.
/// </summary>
public static class CoolerClass
{
    public static int Of(Component cooler, CoolerScoringSettings bounds)
    {
        var specs = cooler.TechnicalSpecs;
        if (SpecReader.GetString(specs, Spec.WaterCooled)?.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) == true)
        {
            double radiator = SpecReader.GetNumber(specs, Spec.RadiatorSize, 0);
            return radiator >= bounds.WaterClass5MinRadiatorMm ? 5 : radiator >= bounds.WaterClass4MinRadiatorMm ? 4 : 0;
        }
        double height = SpecReader.GetNumber(specs, Spec.Height, 0);
        return height <= 0 ? 0 : height < bounds.AirClass2MinHeightMm ? 1 : height < bounds.AirClass3MinHeightMm ? 2 : 3;
    }
}
