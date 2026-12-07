using System.Globalization;
using Struct.DAL.Models;
using Struct.BLL.Core.Specs;

namespace Struct.BLL.Core.Scoring;

public class PerformanceScorer : IPerformanceScorer
{
    public double CalculateScore(Component component, Purpose purpose = Purpose.Gaming)
    {
        if (component.TechnicalSpecs == null) return 0.0;

        string lowerName = component.Name.ToLowerInvariant();
        bool isWork = IsWork(purpose);

        if (TryBenchmark(component, isWork, out var benchmark)) return benchmark;

        return component.Category switch
        {
            Category.Cpu => ScoreCpu(component.TechnicalSpecs, lowerName, isWork),
            Category.Gpu => ScoreGpu(component.TechnicalSpecs, lowerName, isWork),
            Category.Motherboard => ScoreMotherboard(component.TechnicalSpecs, lowerName),
            Category.Ram => ScoreRam(component.TechnicalSpecs, lowerName, isWork),
            Category.Psu => ScorePsu(component.TechnicalSpecs, lowerName),
            Category.Ssd => ScoreStorage(component.TechnicalSpecs, true),
            Category.Hdd => ScoreStorage(component.TechnicalSpecs, false),
            Category.Case => ScoreCase(component.TechnicalSpecs, lowerName),
            Category.Cooler => ScoreCooler(component.TechnicalSpecs, lowerName),
            _ => 0.0
        };
    }

    public ScoreSource SourceOf(Component component, Purpose purpose = Purpose.Gaming) =>
        TryBenchmark(component, IsWork(purpose), out _) ? ScoreSource.Benchmark : ScoreSource.Heuristic;

    private static bool IsWork(Purpose purpose) => purpose switch
    {
        Purpose.Work => true,
        // shortcut: Office reuses the Gaming rules, own rules come in plan step 4.3
        Purpose.Gaming or Purpose.Office => false,
        _ => throw new ArgumentOutOfRangeException(nameof(purpose), purpose, null)
    };

    // Games and office apps lean on per-core speed, Work (render/compile) on all cores; the GPU has one score.
    private static bool TryBenchmark(Component component, bool isWork, out double score)
    {
        score = 0;
        string? spec = component.Category switch
        {
            Category.Cpu => isWork ? Spec.BenchmarkScore : Spec.SingleThreadScore,
            Category.Gpu => Spec.BenchmarkScore,
            _ => null
        };
        return spec != null && component.TechnicalSpecs != null && TryBenchmarkScore(component.TechnicalSpecs, spec, out score);
    }

    private static double ScoreCpu(Dictionary<string, string> specs, string name, bool isWork)
    {
        double cores = SpecReader.GetNumber(specs, Spec.Cores, 4);
        double threads = SpecReader.GetNumber(specs, Spec.Threads, 4);
        double baseClock = SpecReader.GetNumber(specs, Spec.BaseClock, 3.0);
        double boostClock = SpecReader.GetNumber(specs, Spec.BoostClock, 4.0);
        string socket = specs.TryGetValue(Spec.Socket, out var s) ? s.ToUpperInvariant() : "";

        double effectiveCores = isWork ? cores : Math.Min(cores, 8);
        double effectiveThreads = isWork ? threads : Math.Min(threads, 16);

        double coreWeight = isWork ? 30 : 20;
        double threadWeight = isWork ? 10 : 5;
        double baseClockWeight = 5;
        double boostClockWeight = isWork ? 15 : 25; // boost clock is better for gaming

        double rawScore = (effectiveCores * coreWeight) + (effectiveThreads * threadWeight) + 
                          (baseClock * baseClockWeight) + (boostClock * boostClockWeight);
        
        // Generational IPC scaling based on Socket
        double genMultiplier = 0.8; // older sockets
        if (socket.Contains("1700") || socket.Contains("AM5") || socket.Contains("1851")) genMultiplier = 1.3;
        else if (socket.Contains("1200") || socket.Contains("AM4")) genMultiplier = 1.0;
        
        rawScore *= genMultiplier;

        if (name.Contains("x3d")) rawScore += 250; 

        if (!isWork && (name.Contains("threadripper") || name.Contains("xeon") || name.Contains("epyc")))
            rawScore *= 0.2;
        else if (isWork && (name.Contains("threadripper") || name.Contains("xeon w")))
            rawScore += 500;

        // Work builds reach ~3500+ (Threadrippers); Gaming caps around ~850 (8 cores max + IPC + clocks)
        double maxScore = isWork ? 4000 : 850;
        return Normalize(rawScore, 100, maxScore);
    }

    private static double ScoreGpu(Dictionary<string, string> specs, string name, bool isWork)
    {
        double vram = SpecReader.GetNumber(specs, Spec.Vram, 4);
        if (vram == 0) vram = 4; // Fallback for strict minimum VRAM
        double coreClock = Math.Min(SpecReader.GetNumber(specs, Spec.CoreClock, 1000), 3000);

        double effectiveVram = isWork ? vram : Math.Min(vram, 24);

        double tierBonus = 0;
        // Flagship tier
        if (name.Contains(" 4090") || name.Contains(" 5090") || name.Contains("7900 xtx") || name.Contains("3090 ti") || name.Contains("6950 xt")) tierBonus = 1200;
        // High-end tier
        else if (name.Contains(" 4080") || name.Contains(" 5080") || name.Contains("7900 xt") || name.Contains(" 3090") || name.Contains("6900 xt")) tierBonus = 800;
        // Upper mid-range tier
        else if (name.Contains("4070 ti") || name.Contains("7900 gre") || name.Contains("6800 xt") || name.Contains(" 3080") || name.Contains("5070 ti")) tierBonus = 600;
        else if (name.Contains(" 4070") || name.Contains(" 5070") || name.Contains(" 7800") || name.Contains(" 6800") || name.Contains(" 7700") || name.Contains(" 2080 ti") || name.Contains(" 3070 ti")) tierBonus = 500;
        // Mid-range tier
        else if (name.Contains("4060 ti") || name.Contains("6700 xt") || name.Contains("6750 xt") || name.Contains(" 3070") || name.Contains("2080 super")) tierBonus = 350;
        else if (name.Contains(" 4060") || name.Contains(" 5060") || name.Contains(" 7600") || name.Contains(" 3060") || name.Contains(" 2070") || name.Contains(" 6600 xt") || name.Contains("b580")) tierBonus = 250;
        // Budget tier
        else if (name.Contains(" 3050") || name.Contains(" 1660") || name.Contains(" 2060") || name.Contains(" 6600") || name.Contains(" 6500")) tierBonus = 100;

        // Ti / Super / XT variant bumps tier slightly if not caught explicitly above
        if (tierBonus > 0 && (name.EndsWith(" ti") || name.Contains("-ti") || name.Contains("ti super") || name.Contains(" super") || name.Contains(" xt")))
            tierBonus += 100;

        // Near-zero clock weight: clock speeds are not comparable across architectures
        double rawScore = (effectiveVram * 40) + (coreClock * 0.01) + tierBonus;

        if (!isWork && (name.Contains("pro w") || name.Contains("quadro") || name.Contains("rtx a") || 
                        name.Contains("ai top") || name.Contains("ai pro") || 
                        name.Contains("arc pro") || name.Contains("titan") ||
                        name.Contains("radeon pro")))
            rawScore *= 0.2;

        // Top GPUs (5090/4090) reach ~2200
        return Normalize(rawScore, 200, 2400);
    }

    private static double ScoreMotherboard(Dictionary<string, string> specs, string name)
    {
        double ramSlots = SpecReader.GetNumber(specs, Spec.RamSlots, 2);
        double maxRam = SpecReader.GetNumber(specs, Spec.MaxRam, 32);
        
        double tierBonus = 0;
        if (name.Contains("x670") || name.Contains("z790") || name.Contains("x870")) tierBonus = 300;
        else if (name.Contains("z690") || name.Contains("x570")) tierBonus = 200;
        else if (name.Contains("b650") || name.Contains("b760") || name.Contains("z590") || name.Contains("z490") || name.Contains("z390")) tierBonus = 150;
        else if (name.Contains("b550") || name.Contains("b460") || name.Contains("b450") || name.Contains("b365")) tierBonus = 80;

        double rawScore = tierBonus + (ramSlots * 20) + (maxRam * 0.5);
        return Normalize(rawScore, 50, 600);
    }

    private static double ScoreRam(Dictionary<string, string> specs, string name, bool isWork)
    {
        double capacity = SpecReader.GetNumber(specs, Spec.Capacity, 8);
        double speed = SpecReader.GetNumber(specs, Spec.Speed, 2400);
        double modules = SpecReader.GetNumber(specs, Spec.Modules, 1);
        
        string type = specs.TryGetValue(Spec.Type, out var t) ? t.ToUpperInvariant() : "";
        
        // DDR5 bonus scales with speed so slow DDR5 kits don't outscore premium DDR4
        double typeBonus = type.Contains("DDR5") ? (speed > 4800 ? 150 + (speed - 4800) * 0.1 : 50) : type.Contains("DDR4") ? 100 : 20;

        double rawScore = (capacity * 10) + (speed * 0.05) + typeBonus;

        // Large enough that 2x8GB beats 1x32GB for gaming
        if (modules >= 2) rawScore += 300;

        // Penalize unusably small capacity for Gaming
        if (!isWork && capacity < 8) rawScore *= 0.15;

        // High enough that 64GB/128GB kits don't clamp
        return Normalize(rawScore, 100, 2000);
    }

    private static double ScorePsu(Dictionary<string, string> specs, string name)
    {
        double wattage = SpecReader.GetNumber(specs, Spec.Wattage, 500);
        
        // Cap wattage benefit — beyond 1000W has diminishing returns for gaming
        double effectiveWattage = Math.Min(wattage, 1000);
        
        double effMultiplier = 1.0;
        string eff = specs.TryGetValue(Spec.Efficiency, out var e) ? e.ToLowerInvariant() : "";
        if (eff.Contains("platinum") || eff.Contains("titanium")) effMultiplier = 1.3;
        else if (eff.Contains("gold")) effMultiplier = 1.15;
        else if (eff.Contains("bronze")) effMultiplier = 1.05;

        // Modular bonus
        string mod = specs.TryGetValue(Spec.Modular, out var m) ? m.ToLowerInvariant() : "";
        double modBonus = mod.Contains("full") ? 100 : mod.Contains("semi") ? 50 : 0;

        double rawScore = (effectiveWattage * effMultiplier) + modBonus;
        return Normalize(rawScore, 300, 1600);
    }

    private static double ScoreStorage(Dictionary<string, string> specs, bool isSsd)
    {
        double capacity = SpecReader.GetNumber(specs, Spec.Capacity, 500);
        if (specs.TryGetValue(Spec.Capacity, out var rawCap) && rawCap.ToUpperInvariant().Contains("TB")) 
            capacity *= 1000;

        string iface = specs.TryGetValue(Spec.Interface, out var i) ? i.ToLowerInvariant() : "";
        bool isNvme = iface.Contains("nvme") || iface.Contains("pcie") || iface.Contains("m.2");

        // Cap HDD capacity points so a 4TB HDD doesn't beat an NVMe SSD for gaming
        double effectiveCapacity = isSsd ? capacity : Math.Min(capacity, 2000);

        double rawScore = (effectiveCapacity * 0.1) + (isSsd ? 100 : 0) + (isNvme ? 350 : 0);
        return Normalize(rawScore, 50, 1000);
    }

    private static double ScoreCase(Dictionary<string, string> specs, string name)
    {
        double maxGpu = SpecReader.GetNumber(specs, Spec.MaxGpuLength, 300);
        // Cap MaxGpu contribution to 350 so massive server cases don't auto-win
        double effectiveGpuClearance = Math.Min(maxGpu, 350);

        double rawScore = effectiveGpuClearance + (name.Contains("glass") ? 60 : 0) + (name.Contains("mesh") ? 60 : 0);
        return Normalize(rawScore, 200, 600);
    }

    private static double ScoreCooler(Dictionary<string, string> specs, string name)
    {
        bool isWater = specs.TryGetValue(Spec.WaterCooled, out var w) && w.Equals("True", StringComparison.OrdinalIgnoreCase);
        double radSize = SpecReader.GetNumber(specs, Spec.RadiatorSize, 0);
        if (isWater && radSize == 0) radSize = 240; // Fallback for missing rad size
        
        double height = SpecReader.GetNumber(specs, Spec.Height, 100);
        
        // Water: base 100 + radSize * 1.5 (240mm = 460)
        // Air: base 100 + height * 2.0 (160mm tower = 420)
        double rawScore = isWater ? (100 + radSize * 1.5) : (100 + height * 2.0);

        if (name.Contains("noctua") || name.Contains("assassin") || name.Contains("dark rock") || name.Contains("ak620") || name.Contains("phantom spirit") || name.Contains("peerless assassin")) 
            rawScore += 150;
        
        if (name.Contains("lcd") || name.Contains("ryujin") || name.Contains("kraken elite")) 
            rawScore += 100;

        return Normalize(rawScore, 100, 1000);
    }
    

    /// <summary>
    /// The score as shown to people: √ lifts mid-tier parts (0.25 shows as 0.50). It is only for display and for the
    /// CPU↔GPU balance check, which compares the tiers people see; the objective sums the linear score.
    /// </summary>
    public static double Display(double score) => Math.Sqrt(score);

    // Benchmark-backed score: a pre-normalized 0..1 PassMark ratio stored at seed time.
    private static bool TryBenchmarkScore(Dictionary<string, string> specs, string spec, out double score)
    {
        score = 0;
        if (specs.TryGetValue(spec, out var raw) &&
            double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var ratio) &&
            double.IsFinite(ratio))
        {
            score = Math.Clamp(ratio, 0.0, 1.0);
            return true;
        }
        return false;
    }

    // Linear 0..1 position between the heuristic's floor and ceiling.
    private static double Normalize(double value, double min, double max) =>
        Math.Clamp((value - min) / (max - min), 0.0, 1.0);
}