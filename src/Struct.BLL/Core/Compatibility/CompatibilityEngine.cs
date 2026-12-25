using Struct.DAL.Models;
using Struct.BLL.Core.Scoring;
using Struct.BLL.Core.Specs;

namespace Struct.BLL.Core.Compatibility;

public class CompatibilityEngine : ICompatibilityEngine
{
    private readonly CompatibilitySettings _settings;
    private readonly ScoringSettings _scoring;

    public CompatibilityEngine(CompatibilitySettings settings, ScoringSettings scoring)
    {
        _settings = settings;
        _scoring = scoring;
    }

    public CompatibilityResult CheckCompatibility(BuildContext currentBuild, Component candidate)
    {
        var result = new CompatibilityResult();
        
        var testBuild = currentBuild.Clone();
        testBuild.Assign(candidate);

        // socket check (CPU <-> Motherboard <-> Cooler)
        CheckSocketCompatibility(testBuild, result);

        // ram heck (CPU <-> RAM <-> Motherboard)
        CheckRamCompatibility(testBuild, result);

        // power usage check (CPU + GPU vs PSU)
        CheckPowerCompatibility(testBuild, result);

        // sizes check (GPU <-> Case, Motherboard <-> Case)
        CheckPhysicalClearance(testBuild, result);

        // cooling check (CPU TDP vs cooler class)
        CheckCooling(testBuild, result);

        return result;
    }
    
    private void CheckSocketCompatibility(BuildContext build, CompatibilityResult result)
    {
        string? cpuSocket = SpecReader.GetString(build.Cpu?.TechnicalSpecs, Spec.Socket);
        string? moboSocket = SpecReader.GetString(build.Motherboard?.TechnicalSpecs, Spec.Socket);
        string? coolerSockets = SpecReader.GetString(build.Cooler?.TechnicalSpecs, Spec.CpuSockets);

        // CPU vs Motherboard
        if (cpuSocket != null && moboSocket != null)
        {
            if (!CompareClean(cpuSocket, moboSocket))
            {
                result.Conflicts.Add(new(ViolationCode.Socket, [Category.Cpu, Category.Motherboard],
                    $"Socket mismatch: CPU requires {cpuSocket}, but Motherboard is {moboSocket}."));
            }
        }

        // Cooler vs CPU, or vs Motherboard when there is no CPU socket
        var socketToCheck = cpuSocket ?? moboSocket;
        if (socketToCheck != null && coolerSockets != null)
        {
            var supportedCoolerSockets = coolerSockets.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Replace(" ", "").ToUpperInvariant());
            
            if (!supportedCoolerSockets.Contains(socketToCheck.Replace(" ", "").ToUpperInvariant()))
            {
                var (source, slot) = cpuSocket != null ? ("CPU", Category.Cpu) : ("Motherboard", Category.Motherboard);
                result.Conflicts.Add(new(ViolationCode.CoolerSocket, [slot, Category.Cooler],
                    $"Cooler incompatibility: Cooler does not support {source} socket {socketToCheck}."));
            }
        }
    }
    
    private void CheckRamCompatibility(BuildContext build, CompatibilityResult result)
    {
        string? ramType = SpecReader.GetString(build.Ram?.TechnicalSpecs, Spec.Type);
        string? moboRamType = SpecReader.GetString(build.Motherboard?.TechnicalSpecs, Spec.RamType);
        string? cpuMemType = SpecReader.GetString(build.Cpu?.TechnicalSpecs, Spec.MemoryType);

        // RAM vs Motherboard
        if (ramType != null && moboRamType != null)
        {
            if (!CompareClean(ramType, moboRamType))
            {
                result.Conflicts.Add(new(ViolationCode.MemoryType, [Category.Ram, Category.Motherboard],
                    $"Memory mismatch: RAM is {ramType}, but Motherboard supports {moboRamType}."));
            }
        }

        // RAM vs CPU (CPU memory controllers dictate supported RAM)
        if (ramType != null && cpuMemType != null && cpuMemType != "UNKNOWN")
        {
            string? cpuSocket = SpecReader.GetString(build.Cpu?.TechnicalSpecs, Spec.Socket);
            bool isLga1700 = cpuSocket != null && cpuSocket.Contains("1700");
            
            string cleanCpuMem = cpuMemType.Replace(" ", "").ToUpperInvariant();
            string cleanRamType = ramType.Replace(" ", "").ToUpperInvariant();

            if (!cleanCpuMem.Contains(cleanRamType))
            {
                // Special exception: LGA1700 supports both DDR4 and DDR5 memory controllers
                if (!(isLga1700 && (cleanRamType == "DDR4" || cleanRamType == "DDR5")))
                {
                    result.Conflicts.Add(new(ViolationCode.MemoryType, [Category.Ram, Category.Cpu],
                        $"Memory mismatch: CPU supports {cpuMemType}, but selected RAM is {ramType}."));
                }
            }
        }

        // SODIMM vs Desktop Motherboard
        if (build.Ram != null && build.Motherboard != null)
        {
            string ramName = build.Ram.Name.ToLowerInvariant();
            string? moboForm = SpecReader.GetString(build.Motherboard?.TechnicalSpecs, Spec.FormFactor);

            if (ramName.Contains("sodimm") && moboForm != null &&
                !moboForm.Contains("Thin Mini-ITX", StringComparison.OrdinalIgnoreCase) &&
                !moboForm.Contains("Mini-STX", StringComparison.OrdinalIgnoreCase))
            {
                result.Conflicts.Add(new(ViolationCode.MemoryFormat, [Category.Ram, Category.Motherboard],
                    "Form factor mismatch: SODIMM RAM is not compatible with standard desktop motherboards."));
            }
        }

        // RAM module count vs Motherboard slots (skipped when either spec is missing/zero)
        if (build.Ram != null && build.Motherboard != null)
        {
            double modules = SpecReader.GetNumber(build.Ram?.TechnicalSpecs, Spec.Modules, 0);
            double moboSlots = SpecReader.GetNumber(build.Motherboard?.TechnicalSpecs, Spec.RamSlots, 0);

            if (modules > 0 && moboSlots > 0 && modules > moboSlots)
            {
                result.Conflicts.Add(new(ViolationCode.MemorySlots, [Category.Ram, Category.Motherboard],
                    $"Memory slots mismatch: RAM kit has {modules} modules, but Motherboard has only {moboSlots} slots.",
                    modules, moboSlots));
            }

            // RAM total capacity vs Motherboard maximum
            double capacity = SpecReader.GetNumber(build.Ram?.TechnicalSpecs, Spec.Capacity, 0);
            double moboMaxRam = SpecReader.GetNumber(build.Motherboard?.TechnicalSpecs, Spec.MaxRam, 0);

            if (capacity > 0 && moboMaxRam > 0 && capacity > moboMaxRam)
            {
                result.Conflicts.Add(new(ViolationCode.MemoryCapacity, [Category.Ram, Category.Motherboard],
                    $"Memory capacity mismatch: RAM is {capacity}GB, but Motherboard supports at most {moboMaxRam}GB.",
                    capacity, moboMaxRam));
            }
        }
    }
    
    public PowerFacts? Power(BuildContext build)
    {
        if (build.Psu == null) return null;

        // A PSU without a wattage spec reads as 0 W, so the power check rejects it.
        double psuWatts = SpecReader.GetNumber(build.Psu.TechnicalSpecs, Spec.Wattage, 0);
        double cpuTdp = SpecReader.GetNumber(build.Cpu?.TechnicalSpecs, Spec.Tdp, 65); // default if unknown
        double gpuTdp = SpecReader.GetNumber(build.Gpu?.TechnicalSpecs, Spec.Tdp, build.Gpu != null ? 200 : 0);

        return new PowerFacts
        {
            PsuWatts = psuWatts,
            RequiredWatts = (cpuTdp + gpuTdp + _settings.PsuBaseLoadWatts) * _settings.PsuHeadroom
        };
    }

    public bool PsuOversized(BuildContext build, double floorWatts) =>
        Power(build) is { PsuWatts: > 0 } power
        && power.PsuWatts > Math.Max(_settings.PsuMaxRatio * power.RequiredWatts, floorWatts);

    private void CheckPowerCompatibility(BuildContext build, CompatibilityResult result)
    {
        var power = Power(build);
        if (power != null && power.PsuWatts < power.RequiredWatts)
        {
            Category[] slots = (build.Cpu, build.Gpu) switch
            {
                (not null, not null) => [Category.Cpu, Category.Gpu, Category.Psu],
                (not null, null) => [Category.Cpu, Category.Psu],
                (null, not null) => [Category.Gpu, Category.Psu],
                _ => [Category.Psu]
            };
            var required = Math.Ceiling(power.RequiredWatts);
            result.Conflicts.Add(new(ViolationCode.Power, slots,
                $"Insufficient power: System requires ~{required}W, but PSU is {power.PsuWatts}W.", required, power.PsuWatts));
        }
    }
    
    // Skipped when the CPU, the cooler or the TDP is missing, or the cooler class is unknown (0).
    private void CheckCooling(BuildContext build, CompatibilityResult result)
    {
        if (build.Cpu == null || build.Cooler == null) return;
        double tdp = SpecReader.GetNumber(build.Cpu.TechnicalSpecs, Spec.Tdp, 0);
        if (tdp <= 0 || CoolerClass.Of(build.Cooler, _scoring.Cooler) is not { } coolerClass) return;

        int min = _settings.CoolerMinClassByTdp.Where(t => tdp >= t.Key).DefaultIfEmpty().MaxBy(t => t.Key).Value;
        if (coolerClass < min)
            result.Conflicts.Add(new(ViolationCode.CoolerClass, [Category.Cpu, Category.Cooler],
                $"Cooler too weak: CPU TDP {tdp} W needs cooler class {min}+, cooler is class {coolerClass}.", min, coolerClass));
    }

    private void CheckPhysicalClearance(BuildContext build, CompatibilityResult result)
    {
        if (build.Case == null) return;

        // GPU vs Case Length
        if (build.Gpu != null)
        {
            double gpuLength = SpecReader.GetNumber(build.Gpu?.TechnicalSpecs, Spec.Length, 0);
            double caseMaxGpu = SpecReader.GetNumber(build.Case?.TechnicalSpecs, Spec.MaxGpuLength, 999);

            if (caseMaxGpu == 0) caseMaxGpu = 999;

            if (gpuLength > caseMaxGpu)
            {
                result.Conflicts.Add(new(ViolationCode.GpuLength, [Category.Gpu, Category.Case],
                    $"Clearance issue: GPU is {gpuLength}mm long, but Case only supports up to {caseMaxGpu}mm.",
                    gpuLength, caseMaxGpu));
            }
        }

        // Cooler height vs Case clearance (skipped when either spec is missing)
        if (build.Cooler != null)
        {
            double coolerHeight = SpecReader.GetNumber(build.Cooler?.TechnicalSpecs, Spec.Height, 0);
            double caseMaxCooler = SpecReader.GetNumber(build.Case?.TechnicalSpecs, Spec.MaxCoolerHeight, 0);

            if (coolerHeight > 0 && caseMaxCooler > 0 && coolerHeight > caseMaxCooler)
            {
                result.Conflicts.Add(new(ViolationCode.CoolerHeight, [Category.Cooler, Category.Case],
                    $"Cooler height issue: Cooler is {coolerHeight}mm tall, but Case only supports up to {caseMaxCooler}mm.",
                    coolerHeight, caseMaxCooler));
            }
        }

        // Motherboard Form Factor vs Case
        if (build.Motherboard != null)
        {
            string? moboForm = SpecReader.GetString(build.Motherboard?.TechnicalSpecs, Spec.FormFactor);
            string? caseSupported = SpecReader.GetString(build.Case?.TechnicalSpecs, Spec.SupportedMotherboards);

            if (moboForm != null && caseSupported != null)
            {
                // Whole entries only: a substring test let an ATX board into a case listing just "Micro ATX".
                var supported = caseSupported.Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(FormFactorKey)
                    .ToHashSet();
                string cleanMoboForm = FormFactorKey(moboForm);

                if (!supported.Contains(cleanMoboForm))
                    result.Conflicts.Add(new(ViolationCode.BoardSize, [Category.Motherboard, Category.Case],
                        $"Form Factor mismatch: Case does not support {moboForm} motherboards."));
            }
        }
    }
    
    private bool CompareClean(string s1, string s2)
    {
        return s1.Replace(" ", "").Equals(s2.Replace(" ", ""), StringComparison.OrdinalIgnoreCase);
    }

    // "Micro-ATX", "Micro ATX" and a list-repr entry like "['Micro ATX'" all become "MICROATX".
    private static string FormFactorKey(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}
