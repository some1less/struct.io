using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.Core.Specs;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Scoring;

/// <summary>
/// Source: PassMark and the Cores spec. Work uses the CPU Mark (all cores). Gaming and Office use the single-thread
/// rating × min(1, Cores / GamingFullCreditCores); a missing Cores spec leaves the rating as is.
/// </summary>
public sealed class CpuScorer(IBenchmarkProvider benchmarks, ScoringSettings settings) : ICategoryScorer
{
    public Category Category => Category.Cpu;

    public double Score(Component component, Purpose purpose)
    {
        if (purpose == Purpose.Work) return benchmarks.Ratio(component, BenchmarkMetric.CpuMultiThread) ?? 0;
        // shortcut: Office reuses the Gaming rules until issue #34 removes it
        double cores = SpecReader.GetNumber(component.TechnicalSpecs, Spec.Cores, 0);
        double factor = cores <= 0 ? 1 : Math.Min(1, cores / settings.GamingFullCreditCores);
        return (benchmarks.Ratio(component, BenchmarkMetric.CpuSingleThread) ?? 0) * factor;
    }
}

/// <summary>Source: PassMark G3D Mark, for every purpose.</summary>
public sealed class GpuScorer(IBenchmarkProvider benchmarks) : ICategoryScorer
{
    public Category Category => Category.Gpu;

    public double Score(Component component, Purpose purpose) => benchmarks.Ratio(component, BenchmarkMetric.Gpu) ?? 0;
}

internal static class Curve
{
    public static double Clamp01(double v) => double.IsNaN(v) ? 0 : Math.Clamp(v, 0, 1);

    /// <summary>log2(value / baseline) / span, capped to 0..1; 0 for a missing (non-positive) value.</summary>
    public static double Log(double value, double baseline, double span) =>
        value <= 0 ? 0 : Clamp01(Math.Log2(value / baseline) / span);
}

/// <summary>Source: the Capacity and Speed specs. share × capacity (log-scaled: 0 at the base, 1 from what is enough for the purpose) + (1 − share) × speed (against a reference MHz).</summary>
public sealed class RamScorer(ScoringSettings settings) : ICategoryScorer
{
    public Category Category => Category.Ram;

    public double Score(Component component, Purpose purpose)
    {
        var s = settings.Ram;
        double gb = SpecReader.GetNumber(component.TechnicalSpecs, Spec.Capacity, 0);
        double cap = Curve.Log(gb, s.CapBaseGb, Math.Log2(s.EnoughGb[purpose] / s.CapBaseGb));
        double speed = Curve.Clamp01(SpecReader.GetNumber(component.TechnicalSpecs, Spec.Speed, 0) / s.ReferenceMhz);
        return s.CapacityShare * cap + (1 - s.CapacityShare) * speed;
    }
}

/// <summary>
/// Source: the Type, Interface and Capacity specs. Speed share (per purpose) × interface bandwidth (log-scaled; HDD at its own
/// bandwidth, unknown interface 0) + the rest × capacity (log-scaled).
/// </summary>
public sealed class StorageScorer(Category category, ScoringSettings settings) : ICategoryScorer
{
    private readonly StorageScoringSettings _s = settings.Storage;
    private readonly Dictionary<string, double> _bandwidths = new(settings.Storage.InterfaceBandwidthGBps, StringComparer.OrdinalIgnoreCase);
    private readonly double _speedSpan = Math.Log2(settings.Storage.InterfaceBandwidthGBps.Values.Max() / settings.Storage.HddBandwidthGBps);

    public Category Category => category;

    public double Score(Component component, Purpose purpose)
    {
        double hdd = _s.HddBandwidthGBps;
        bool isHdd = SpecReader.GetString(component.TechnicalSpecs, Spec.Type)?.Trim().Equals("HDD", StringComparison.OrdinalIgnoreCase) == true;
        double bandwidth = isHdd ? hdd
            : SpecReader.GetString(component.TechnicalSpecs, Spec.Interface) is { } name && _bandwidths.TryGetValue(name.Trim(), out var bw) ? bw : 0;
        double speed = Curve.Log(bandwidth, hdd, _speedSpan);
        double cap = Curve.Log(SpecReader.GetNumber(component.TechnicalSpecs, Spec.Capacity, 0), _s.CapBaseGb, _s.CapLogSpan);
        double share = _s.SpeedShare[purpose];
        return share * speed + (1 - share) * cap;
    }
}

/// <summary>Source: <see cref="CoolerClass"/> (WaterCooled, RadiatorSize, Height specs) / 5.</summary>
public sealed class CoolerScorer(ScoringSettings settings) : ICategoryScorer
{
    public Category Category => Category.Cooler;

    public double Score(Component component, Purpose purpose) => (CoolerClass.Of(component, settings.Cooler) ?? 0) / 5.0;
}

/// <summary>Source: the MaxRam and RamSlots specs. share × max RAM (log-scaled) + (1 − share) × slots (against a full set).</summary>
public sealed class MotherboardScorer(ScoringSettings settings) : ICategoryScorer
{
    public Category Category => Category.Motherboard;

    public double Score(Component component, Purpose purpose)
    {
        var s = settings.Board;
        double maxRam = Curve.Log(SpecReader.GetNumber(component.TechnicalSpecs, Spec.MaxRam, 0), s.MaxRamBaseGb, s.MaxRamLogSpan);
        double slots = Curve.Clamp01(SpecReader.GetNumber(component.TechnicalSpecs, Spec.RamSlots, 0) / s.FullSlots);
        return s.MaxRamShare * maxRam + (1 - s.MaxRamShare) * slots;
    }
}

/// <summary>Source: the MaxGpuLength and MaxCoolerHeight specs, each against the longest GPU / tallest air cooler in the catalog.</summary>
public sealed class CaseScorer(ScoringSettings settings) : ICategoryScorer
{
    public Category Category => Category.Case;

    public double Score(Component component, Purpose purpose)
    {
        var s = settings.Case;
        double gpu = Curve.Clamp01(SpecReader.GetNumber(component.TechnicalSpecs, Spec.MaxGpuLength, 0) / s.RefGpuLengthMm);
        double cooler = Curve.Clamp01(SpecReader.GetNumber(component.TechnicalSpecs, Spec.MaxCoolerHeight, 0) / s.RefCoolerHeightMm);
        return s.GpuShare * gpu + (1 - s.GpuShare) * cooler;
    }
}
