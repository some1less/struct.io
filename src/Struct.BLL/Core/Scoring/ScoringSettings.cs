namespace Struct.BLL.Core.Scoring;

public record ScoringSettings
{
    /// <summary>Gaming and Office: a CPU with fewer cores than this has its single-thread score scaled by cores / this.</summary>
    public double GamingFullCreditCores { get; init; }
    public RamScoringSettings Ram { get; init; } = new();
    public StorageScoringSettings Storage { get; init; } = new();
    public CoolerScoringSettings Cooler { get; init; } = new();
    public BoardScoringSettings Board { get; init; } = new();
    public CaseScoringSettings Case { get; init; } = new();

    /// <summary>Fails at startup on a missing or non-positive value (a missing key binds to 0).</summary>
    public ScoringSettings Validated()
    {
        Positive(GamingFullCreditCores, nameof(GamingFullCreditCores));
        Ram.Validate();
        Storage.Validate();
        Cooler.Validate();
        Board.Validate();
        Case.Validate();
        return this;
    }

    internal static void Positive(double value, string name)
    {
        if (!(value > 0)) throw new InvalidOperationException($"Engine:Scoring needs a positive {name}, got {value}.");
    }

    internal static void Share(double value, string name)
    {
        if (!(value > 0 && value < 1)) throw new InvalidOperationException($"Engine:Scoring needs {name} between 0 and 1 (exclusive), got {value}.");
    }
}

/// <summary>cap = log2(min(GB, EnoughGb) / CapBaseGb) / CapLogSpan, speed = MHz / ReferenceMhz, both capped to 0..1.
/// The scale does not end at EnoughGb: each doubling of RAM is worth the same for every purpose, and the purpose only sets where it stops.</summary>
public record RamScoringSettings
{
    public double CapacityShare { get; init; }
    /// <summary>Capacity above this scores no more, so the money goes to other slots.</summary>
    public Dictionary<Purpose, double> EnoughGb { get; init; } = new();
    public double CapBaseGb { get; init; }
    public double CapLogSpan { get; init; }
    public double ReferenceMhz { get; init; }

    internal void Validate()
    {
        ScoringSettings.Share(CapacityShare, "Ram:CapacityShare");
        ScoringSettings.Positive(CapBaseGb, "Ram:CapBaseGb");
        foreach (var purpose in Enum.GetValues<Purpose>())
            if (!(EnoughGb.GetValueOrDefault(purpose) > CapBaseGb))
                throw new InvalidOperationException($"Engine:Scoring needs Ram:EnoughGb:{purpose} above Ram:CapBaseGb ({CapBaseGb}), got {EnoughGb.GetValueOrDefault(purpose)}.");
        ScoringSettings.Positive(CapLogSpan, "Ram:CapLogSpan");
        ScoringSettings.Positive(ReferenceMhz, "Ram:ReferenceMhz");
    }
}

/// <summary>Speed is log-scaled from <see cref="HddBandwidthGBps"/> up to the fastest interface in the table; an unknown interface scores 0 speed.</summary>
public record StorageScoringSettings
{
    public Dictionary<Purpose, double> SpeedShare { get; init; } = new();
    public double HddBandwidthGBps { get; init; }
    public Dictionary<string, double> InterfaceBandwidthGBps { get; init; } = new();
    public double CapBaseGb { get; init; }
    public double CapLogSpan { get; init; }

    internal void Validate()
    {
        foreach (var purpose in Enum.GetValues<Purpose>())
            ScoringSettings.Share(SpeedShare.GetValueOrDefault(purpose), $"Storage:SpeedShare:{purpose}");
        ScoringSettings.Positive(HddBandwidthGBps, "Storage:HddBandwidthGBps");
        ScoringSettings.Positive(CapBaseGb, "Storage:CapBaseGb");
        ScoringSettings.Positive(CapLogSpan, "Storage:CapLogSpan");
        if (InterfaceBandwidthGBps.Count == 0) throw new InvalidOperationException("Engine:Scoring needs Storage:InterfaceBandwidthGBps.");
        foreach (var (name, bandwidth) in InterfaceBandwidthGBps)
        {
            ScoringSettings.Positive(bandwidth, $"Storage:InterfaceBandwidthGBps:{name}");
            if (bandwidth <= HddBandwidthGBps) throw new InvalidOperationException($"Engine:Scoring needs {name} above the HDD bandwidth.");
        }
    }
}

/// <summary>Class bounds: air by height (mm), water by radiator size (mm). See <see cref="CoolerClass"/>.</summary>
public record CoolerScoringSettings
{
    public double AirClass2MinHeightMm { get; init; }
    public double AirClass3MinHeightMm { get; init; }
    public double WaterClass4MinRadiatorMm { get; init; }
    public double WaterClass5MinRadiatorMm { get; init; }

    internal void Validate()
    {
        ScoringSettings.Positive(AirClass2MinHeightMm, nameof(AirClass2MinHeightMm));
        ScoringSettings.Positive(AirClass3MinHeightMm, nameof(AirClass3MinHeightMm));
        ScoringSettings.Positive(WaterClass4MinRadiatorMm, nameof(WaterClass4MinRadiatorMm));
        ScoringSettings.Positive(WaterClass5MinRadiatorMm, nameof(WaterClass5MinRadiatorMm));
    }
}

public record BoardScoringSettings
{
    public double MaxRamShare { get; init; }
    public double MaxRamBaseGb { get; init; }
    public double MaxRamLogSpan { get; init; }
    public double FullSlots { get; init; }

    internal void Validate()
    {
        ScoringSettings.Share(MaxRamShare, "Board:MaxRamShare");
        ScoringSettings.Positive(MaxRamBaseGb, "Board:MaxRamBaseGb");
        ScoringSettings.Positive(MaxRamLogSpan, "Board:MaxRamLogSpan");
        ScoringSettings.Positive(FullSlots, "Board:FullSlots");
    }
}

public record CaseScoringSettings
{
    public double GpuShare { get; init; }
    public double RefGpuLengthMm { get; init; }
    public double RefCoolerHeightMm { get; init; }

    internal void Validate()
    {
        ScoringSettings.Share(GpuShare, "Case:GpuShare");
        ScoringSettings.Positive(RefGpuLengthMm, "Case:RefGpuLengthMm");
        ScoringSettings.Positive(RefCoolerHeightMm, "Case:RefCoolerHeightMm");
    }
}
