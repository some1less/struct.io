namespace Struct.BLL.Core.Scoring;

public record ScoringSettings
{
    /// <summary>Gaming and Office: a CPU with fewer cores than this has its single-thread score scaled by cores / this.</summary>
    public double GamingFullCreditCores { get; init; }

    /// <summary>Fails at startup on a value of 0 or less (a missing key binds to 0).</summary>
    public ScoringSettings Validated() => GamingFullCreditCores > 0
        ? this
        : throw new InvalidOperationException(
            $"Engine:Scoring needs positive values, got GamingFullCreditCores={GamingFullCreditCores}.");
}
