using Struct.BLL.Core.Compatibility;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

/// <summary>
/// Characterization tests pinning the CompatibilityEngine's current behavior. The "✅ verified
/// correct" cases mirror the manual review (Feedback - Compatibility Engine); the KnownGap cases
/// pin today's (incorrect) behavior so a Phase-2 fix will deliberately flip them.
/// </summary>
public class CompatibilityEngineTests
{
    private readonly CompatibilityEngine _engine = new(TestConfig.Compatibility, TestConfig.Scoring);

    // ---- Conflicts ------------------------------------------------------

    private static ComponentBuilder Part(Category category) => ComponentBuilder.New(category, $"{category}");

    /// <summary>The last part of each case is the candidate.</summary>
    public static TheoryData<ViolationCode, Component[], Category[], double?, double?> Conflicts => new()
    {
        { ViolationCode.Socket, [Part(Category.Cpu).Spec("Socket", "AM5"), Part(Category.Motherboard).Spec("Socket", "AM4")],
            [Category.Cpu, Category.Motherboard], null, null },
        { ViolationCode.CoolerSocket, [Part(Category.Cpu).Spec("Socket", "AM5"), Part(Category.Cooler).Spec("CpuSockets", "LGA1700")],
            [Category.Cpu, Category.Cooler], null, null },
        { ViolationCode.CoolerSocket, [Part(Category.Motherboard).Spec("Socket", "AM5"), Part(Category.Cooler).Spec("CpuSockets", "LGA1700")],
            [Category.Motherboard, Category.Cooler], null, null },
        { ViolationCode.MemoryType, [Part(Category.Motherboard).Spec("RamType", "DDR4"), Part(Category.Ram).Spec("Type", "DDR5")],
            [Category.Ram, Category.Motherboard], null, null },
        { ViolationCode.MemoryType, [Part(Category.Cpu).Spec("MemoryType", "DDR4"), Part(Category.Ram).Spec("Type", "DDR5")],
            [Category.Ram, Category.Cpu], null, null },
        { ViolationCode.MemoryFormat, [Part(Category.Motherboard).Spec("FormFactor", "ATX"), ComponentBuilder.New(Category.Ram, "sodimm kit")],
            [Category.Ram, Category.Motherboard], null, null },
        { ViolationCode.MemorySlots, [Part(Category.Motherboard).Spec("RamSlots", "2"), Part(Category.Ram).Spec("Modules", "4")],
            [Category.Ram, Category.Motherboard], 4, 2 },
        { ViolationCode.MemoryCapacity, [Part(Category.Motherboard).Spec("MaxRam", "32"), Part(Category.Ram).Spec("Capacity", "128")],
            [Category.Ram, Category.Motherboard], 128, 32 },
        { ViolationCode.Power, [Part(Category.Cpu).Spec("TDP", "253"), Part(Category.Gpu).Spec("TDP", "450"), Part(Category.Psu).Spec("Wattage", "450")],
            [Category.Cpu, Category.Gpu, Category.Psu], 979, 450 },
        { ViolationCode.Power, [Part(Category.Cpu).Spec("TDP", "253"), Part(Category.Psu).Spec("Wattage", "300")],
            [Category.Cpu, Category.Psu], 394, 300 },
        { ViolationCode.Power, [Part(Category.Gpu).Spec("TDP", "450"), Part(Category.Psu).Spec("Wattage", "450")],
            [Category.Gpu, Category.Psu], 735, 450 },
        { ViolationCode.CoolerClass, [Part(Category.Cpu).Spec("TDP", "250"), Part(Category.Cooler).Spec("WaterCooled", "False").Spec("Height", "136")],
            [Category.Cpu, Category.Cooler], 4, 2 },
        { ViolationCode.GpuLength, [Part(Category.Gpu).Spec("Length", "350"), Part(Category.Case).Spec("MaxGpuLength", "300")],
            [Category.Gpu, Category.Case], 350, 300 },
        { ViolationCode.CoolerHeight, [Part(Category.Cooler).Spec("Height", "165"), Part(Category.Case).Spec("MaxCoolerHeight", "77")],
            [Category.Cooler, Category.Case], 165, 77 },
        { ViolationCode.BoardSize, [Part(Category.Motherboard).Spec("FormFactor", "ATX"), Part(Category.Case).Spec("SupportedMotherboards", "Mini-ITX")],
            [Category.Motherboard, Category.Case], null, null },
    };

    [Theory]
    [MemberData(nameof(Conflicts))]
    public void AViolation_CarriesItsCode_ThePartsThatDoNotGoTogether_AndTheNumbers(
        ViolationCode code, Component[] parts, Category[] slots, double? needs, double? has)
    {
        var build = new BuildContext();
        foreach (var part in parts[..^1]) build.Assign(part);

        var result = _engine.CheckCompatibility(build, parts[^1]);

        var conflict = Assert.Single(result.Conflicts);
        Assert.Equal(code, conflict.Code);
        Assert.Equal(slots, conflict.Slots);
        Assert.Equal(needs, conflict.Needs);
        Assert.Equal(has, conflict.Has);
    }

    // ---- Cooling --------------------------------------------------------

    private static Component CpuWithTdp(string? tdp) =>
        tdp == null ? ComponentBuilder.New(Category.Cpu, "cpu") : ComponentBuilder.New(Category.Cpu, "cpu").Spec("TDP", tdp);
    private static Component AirCooler(string height) => ComponentBuilder.New(Category.Cooler, "air").Spec("WaterCooled", "False").Spec("Height", height);
    private static Component Aio(string radiator) => ComponentBuilder.New(Category.Cooler, "aio").Spec("WaterCooled", "True").Spec("RadiatorSize", radiator);

    [Fact]
    public void Cooling_250WCpu_WithAir136_IsRejected_WithTheClassesInTheMessage()
    {
        var build = new BuildContext { Cpu = CpuWithTdp("250") };

        var result = _engine.CheckCompatibility(build, AirCooler("136"));

        Assert.Equal(["Cooler too weak: CPU TDP 250 W needs cooler class 4+, cooler is class 2."], result.Violations);
    }

    [Fact]
    public void Cooling_250WCpu_With360Aio_IsAccepted() =>
        Assert.True(_engine.CheckCompatibility(new BuildContext { Cpu = CpuWithTdp("250") }, Aio("360")).IsCompatible);

    [Fact]
    public void Cooling_SmallAio_IsJudged_NotTreatedAsUnknown()
    {
        Assert.False(_engine.CheckCompatibility(new BuildContext { Cpu = CpuWithTdp("250") }, Aio("120")).IsCompatible);
        Assert.True(_engine.CheckCompatibility(new BuildContext { Cpu = CpuWithTdp("150") }, Aio("120")).IsCompatible);
    }

    [Fact]
    public void Cooling_TheHighestMatchingTdpKeyWins()
    {
        Assert.True(_engine.CheckCompatibility(new BuildContext { Cpu = CpuWithTdp("150") }, AirCooler("152")).IsCompatible);
        Assert.False(_engine.CheckCompatibility(new BuildContext { Cpu = CpuWithTdp("150") }, AirCooler("120")).IsCompatible);
        Assert.False(_engine.CheckCompatibility(new BuildContext { Cpu = CpuWithTdp("249") }, AirCooler("120")).IsCompatible);
        Assert.True(_engine.CheckCompatibility(new BuildContext { Cpu = CpuWithTdp("249") }, Aio("240")).IsCompatible);
    }

    [Fact]
    public void Cooling_65WCpu_WithClass1_IsAccepted() =>
        Assert.True(_engine.CheckCompatibility(new BuildContext { Cpu = CpuWithTdp("65") }, AirCooler("70")).IsCompatible);

    [Fact]
    public void Cooling_IsSkipped_WhenTdpOrCoolerClassIsUnknown()
    {
        Assert.True(_engine.CheckCompatibility(new BuildContext { Cpu = CpuWithTdp(null) }, AirCooler("70")).IsCompatible);
        Assert.True(_engine.CheckCompatibility(new BuildContext { Cpu = CpuWithTdp("250") }, ComponentBuilder.New(Category.Cooler, "bare")).IsCompatible);
        Assert.True(_engine.CheckCompatibility(new BuildContext { Cooler = AirCooler("70") }, ComponentBuilder.New(Category.Gpu, "gpu")).IsCompatible);
    }

    [Fact]
    public void Cooling_ChecksACpuCandidate_AgainstTheCoolerAlreadyInTheBuild()
    {
        var build = new BuildContext { Cooler = AirCooler("136") };

        Assert.False(_engine.CheckCompatibility(build, CpuWithTdp("250")).IsCompatible);
        Assert.True(_engine.CheckCompatibility(build, CpuWithTdp("120")).IsCompatible);
    }

    // ---- Socket ---------------------------------------------------------

    [Fact]
    public void Socket_Am5Cpu_With_Am4Motherboard_IsRejected()
    {
        var build = new BuildContext { Cpu = ComponentBuilder.New(Category.Cpu, "Ryzen 7 7800X3D").Spec("Socket", "AM5") };
        Component mobo = ComponentBuilder.New(Category.Motherboard, "B450 Tomahawk").Spec("Socket", "AM4");

        var result = _engine.CheckCompatibility(build, mobo);

        Assert.False(result.IsCompatible);
        Assert.Contains(result.Violations, v => v.Contains("Socket mismatch"));
    }

    [Fact]
    public void Socket_Am5Cpu_With_Am5Motherboard_IsAccepted()
    {
        var build = new BuildContext { Cpu = ComponentBuilder.New(Category.Cpu, "Ryzen 7 7800X3D").Spec("Socket", "AM5") };
        Component mobo = ComponentBuilder.New(Category.Motherboard, "B650 Tomahawk").Spec("Socket", "AM5");

        Assert.True(_engine.CheckCompatibility(build, mobo).IsCompatible);
    }

    [Fact]
    public void Cooler_WithoutCommonSocket_OnBoard_NoCpu_IsRejected()
    {
        var build = new BuildContext { Motherboard = ComponentBuilder.New(Category.Motherboard, "X870 Eagle").Spec("Socket", "AM5") };
        Component cooler = ComponentBuilder.New(Category.Cooler, "Akasa LP").Spec("CpuSockets", "LGA1156, LGA1155, LGA1150, LGA1151, LGA1200");

        var result = _engine.CheckCompatibility(build, cooler);

        Assert.False(result.IsCompatible);
        Assert.Contains(result.Violations, v => v.Contains("does not support Motherboard socket AM5"));
    }

    [Fact]
    public void Cooler_WithCommonSocket_OnBoard_NoCpu_IsAccepted()
    {
        var build = new BuildContext { Motherboard = ComponentBuilder.New(Category.Motherboard, "X870 Eagle").Spec("Socket", "AM5") };
        Component cooler = ComponentBuilder.New(Category.Cooler, "Tower").Spec("CpuSockets", "AM4, AM5");

        Assert.True(_engine.CheckCompatibility(build, cooler).IsCompatible);
    }

    [Fact]
    public void Cooler_UnsupportedCpuSocket_IsRejected()
    {
        var build = new BuildContext { Cpu = ComponentBuilder.New(Category.Cpu, "Ryzen 7 7800X3D").Spec("Socket", "AM5") };
        Component cooler = ComponentBuilder.New(Category.Cooler, "Intel Cooler").Spec("CpuSockets", "LGA1700");

        var result = _engine.CheckCompatibility(build, cooler);

        Assert.False(result.IsCompatible);
        Assert.Contains(result.Violations, v => v.Contains("does not support CPU socket AM5"));
    }

    [Fact]
    public void Cooler_MissingCpuSockets_OnBoard_SilentlyPasses()
    {
        var build = new BuildContext { Motherboard = ComponentBuilder.New(Category.Motherboard, "X870 Eagle").Spec("Socket", "AM5") };
        Component cooler = ComponentBuilder.New(Category.Cooler, "Unknown Cooler");

        Assert.True(_engine.CheckCompatibility(build, cooler).IsCompatible);
    }

    [Fact]
    public void Cooler_CpuWithoutSocketSpec_FallsBackToBoardSocket()
    {
        var build = new BuildContext
        {
            Cpu = ComponentBuilder.New(Category.Cpu, "Unknown CPU"),
            Motherboard = ComponentBuilder.New(Category.Motherboard, "X870 Eagle").Spec("Socket", "AM5")
        };
        Component cooler = ComponentBuilder.New(Category.Cooler, "Intel Cooler").Spec("CpuSockets", "LGA1700");

        var result = _engine.CheckCompatibility(build, cooler);

        Assert.False(result.IsCompatible);
        Assert.Contains(result.Violations, v => v.Contains("does not support Motherboard socket AM5"));
    }

    // ---- Memory ---------------------------------------------------------

    [Fact]
    public void Memory_Ddr4Ram_On_Lga1700CpuTaggedDdr5_IsAccepted_ViaDualControllerException()
    {
        var build = new BuildContext
        {
            Cpu = ComponentBuilder.New(Category.Cpu, "Core i5-12600K")
                .Spec("Socket", "LGA1700").Spec("MemoryType", "DDR5")
        };
        Component ram = ComponentBuilder.New(Category.Ram, "Corsair Vengeance 32GB").Spec("Type", "DDR4");

        Assert.True(_engine.CheckCompatibility(build, ram).IsCompatible);
    }

    [Fact]
    public void Memory_Ddr4Ram_With_Ddr5Motherboard_IsRejected()
    {
        var build = new BuildContext
        {
            Motherboard = ComponentBuilder.New(Category.Motherboard, "B650").Spec("RamType", "DDR5")
        };
        Component ram = ComponentBuilder.New(Category.Ram, "Corsair Vengeance 32GB").Spec("Type", "DDR4");

        var result = _engine.CheckCompatibility(build, ram);

        Assert.False(result.IsCompatible);
        Assert.Contains(result.Violations, v => v.Contains("Memory mismatch"));
    }

    [Fact]
    public void Ram_ModuleCount_ExceedingMotherboardSlots_IsRejected()
    {
        // Phase 2: a 4-stick kit cannot fit a 2-slot board.
        var build = new BuildContext
        {
            Motherboard = ComponentBuilder.New(Category.Motherboard, "B650I ITX").Spec("RamSlots", "2")
        };
        Component ram = ComponentBuilder.New(Category.Ram, "Corsair 4x16GB")
            .Spec("Modules", "4").Spec("Capacity", "64");

        var result = _engine.CheckCompatibility(build, ram);

        Assert.False(result.IsCompatible);
        Assert.Contains(result.Violations, v => v.Contains("slot"));
    }

    [Fact]
    public void Ram_TotalCapacity_ExceedingMotherboardMax_IsRejected()
    {
        var build = new BuildContext
        {
            Motherboard = ComponentBuilder.New(Category.Motherboard, "A320M").Spec("MaxRam", "32").Spec("RamSlots", "2")
        };
        Component ram = ComponentBuilder.New(Category.Ram, "Corsair 2x64GB")
            .Spec("Modules", "2").Spec("Capacity", "128");

        var result = _engine.CheckCompatibility(build, ram);

        Assert.False(result.IsCompatible);
        Assert.Contains(result.Violations, v => v.Contains("capacity"));
    }

    [Fact]
    public void Ram_FittingSlotsAndCapacity_IsAccepted()
    {
        var build = new BuildContext
        {
            Motherboard = ComponentBuilder.New(Category.Motherboard, "B650 Tomahawk").Spec("RamSlots", "4").Spec("MaxRam", "128")
        };
        Component ram = ComponentBuilder.New(Category.Ram, "Corsair 2x16GB")
            .Spec("Modules", "2").Spec("Capacity", "32");

        Assert.True(_engine.CheckCompatibility(build, ram).IsCompatible);
    }

    // ---- Power ----------------------------------------------------------

    [Fact]
    public void Power_HighEndCpuGpu_With_UndersizedPsu_IsRejected()
    {
        var build = new BuildContext
        {
            Cpu = ComponentBuilder.New(Category.Cpu, "Core i9-14900K").Spec("TDP", "253"),
            Gpu = ComponentBuilder.New(Category.Gpu, "RTX 4090").Spec("TDP", "450")
        };
        Component psu = ComponentBuilder.New(Category.Psu, "Corsair 450W").Spec("Wattage", "450");

        var result = _engine.CheckCompatibility(build, psu);

        Assert.False(result.IsCompatible);
        // Pins the formula: (253 + 450 + 50) * 1.3 = 978.9 -> ceil 979
        Assert.Contains(result.Violations, v => v.Contains("979"));
    }

    [Fact]
    public void Power_UsesTdpsBaseLoadAndHeadroom_WithDefaults()
    {
        var full = new BuildContext
        {
            Cpu = ComponentBuilder.New(Category.Cpu, "Core i9-14900K").Spec("TDP", "253"),
            Gpu = ComponentBuilder.New(Category.Gpu, "RTX 4090").Spec("TDP", "450")
        };
        var noSpecs = new BuildContext
        {
            Cpu = ComponentBuilder.New(Category.Cpu, "CPU"),
            Gpu = ComponentBuilder.New(Category.Gpu, "GPU")
        };

        full.Assign(ComponentBuilder.New(Category.Psu, "PSU").Spec("Wattage", "1000"));
        noSpecs.Assign(ComponentBuilder.New(Category.Psu, "PSU").Spec("Wattage", "1000"));

        Assert.Equal((253 + 450 + 50) * 1.3, _engine.Power(full)!.RequiredWatts, precision: 6);
        Assert.Equal((65 + 200 + 50) * 1.3, _engine.Power(noSpecs)!.RequiredWatts, precision: 6);
        Assert.Equal(1000, _engine.Power(full)!.PsuWatts);
    }

    [Fact]
    public void Power_IsNull_WithoutPsu_AndZeroWatts_WithoutWattageSpec()
    {
        var build = new BuildContext();
        Assert.Null(_engine.Power(build));

        build.Assign(ComponentBuilder.New(Category.Psu, "PSU"));
        Assert.Equal(0, _engine.Power(build)!.PsuWatts);
    }

    [Fact]
    public void Power_PsuWithoutWattage_IsRejected()
    {
        var build = new BuildContext { Cpu = ComponentBuilder.New(Category.Cpu, "CPU").Spec("TDP", "253") };

        Assert.False(_engine.CheckCompatibility(build, ComponentBuilder.New(Category.Psu, "PSU")).IsCompatible);
    }

    [Fact]
    public void Power_AmpleWattage_IsAccepted()
    {
        var build = new BuildContext
        {
            Cpu = ComponentBuilder.New(Category.Cpu, "Ryzen 7 7800X3D").Spec("TDP", "120"),
            Gpu = ComponentBuilder.New(Category.Gpu, "RTX 4070").Spec("TDP", "200")
        };
        Component psu = ComponentBuilder.New(Category.Psu, "Corsair 750W").Spec("Wattage", "750");

        Assert.True(_engine.CheckCompatibility(build, psu).IsCompatible);
    }

    [Fact]
    public void Power_Headroom_ComesFromSettings()
    {
        var build = new BuildContext
        {
            Cpu = ComponentBuilder.New(Category.Cpu, "Ryzen 7 7800X3D").Spec("TDP", "120"),
            Gpu = ComponentBuilder.New(Category.Gpu, "RTX 4070").Spec("TDP", "200")
        };
        Component psu = ComponentBuilder.New(Category.Psu, "Corsair 750W").Spec("Wattage", "750");
        var strict = new CompatibilityEngine(TestConfig.Compatibility with { PsuHeadroom = 2.5 }, TestConfig.Scoring);

        Assert.False(strict.CheckCompatibility(build, psu).IsCompatible); // (120 + 200 + 50) * 2.5 = 925
    }

    // ---- PSU oversize cap ------------------------------------------------

    private static BuildContext BuildWithPsu(string? wattage)
    {
        // (65 + 100 + 50) * 1.3 = 279.5 W required, so the cap is 559 W.
        var psu = ComponentBuilder.New(Category.Psu, "PSU");
        if (wattage != null) psu.Spec("Wattage", wattage);
        return new BuildContext
        {
            Cpu = ComponentBuilder.New(Category.Cpu, "CPU").Spec("TDP", "65"),
            Gpu = ComponentBuilder.New(Category.Gpu, "GPU").Spec("TDP", "100"),
            Psu = psu
        };
    }

    [Fact]
    public void PsuOversized_AboveTwiceRequired_IsTrue() =>
        Assert.True(_engine.PsuOversized(BuildWithPsu("560"), 0));

    [Fact]
    public void PsuOversized_AtExactlyTwiceRequired_IsFalse() =>
        Assert.False(_engine.PsuOversized(BuildWithPsu("559"), 0));

    [Fact]
    public void PsuOversized_FloorAboveTheCap_LiftsIt() =>
        Assert.False(_engine.PsuOversized(BuildWithPsu("1000"), 1000));

    // ---- Physical clearance --------------------------------------------

    [Theory]
    [InlineData("ATX", "Micro ATX, Mini ITX", false)]   // "MICROATX" contains "ATX": a substring test let this through
    [InlineData("EATX", "Micro ATX, Mini ITX", false)]
    [InlineData("EATX", "ATX, Micro ATX, Mini ITX", false)]
    [InlineData("EATX", "EATX, ATX, Micro ATX, Mini ITX", true)]
    [InlineData("E-ATX", "EATX, ATX", true)]
    [InlineData("ATX", "EATX, ATX", true)]
    [InlineData("Micro ATX", "ATX, Micro-ATX, Mini-ITX", true)]
    [InlineData("Mini ITX", "['ATX', 'Micro ATX', 'Mini ITX']", true)]
    public void Clearance_BoardFormFactor_MatchesWholeCaseEntries(string board, string caseBoards, bool fits)
    {
        var build = new BuildContext
        {
            Motherboard = ComponentBuilder.New(Category.Motherboard, "Board").Spec("FormFactor", board)
        };
        Component pcCase = ComponentBuilder.New(Category.Case, "Case").Spec("SupportedMotherboards", caseBoards);

        var result = _engine.CheckCompatibility(build, pcCase);

        Assert.Equal(fits, result.IsCompatible);
        if (!fits) Assert.Contains(result.Violations, v => v.Contains(board));
    }

    [Fact]
    public void Clearance_GpuLongerThanCase_IsRejected()
    {
        var build = new BuildContext
        {
            Gpu = ComponentBuilder.New(Category.Gpu, "RTX 4090 Gaming OC").Spec("Length", "350")
        };
        Component pcCase = ComponentBuilder.New(Category.Case, "Tiny ITX")
            .Spec("MaxGpuLength", "300").Spec("SupportedMotherboards", "Mini-ITX");

        var result = _engine.CheckCompatibility(build, pcCase);

        Assert.False(result.IsCompatible);
        Assert.Contains(result.Violations, v => v.Contains("Clearance issue"));
    }

    // ---- KNOWN GAPS (pin current behavior; Phase-2 fixes will flip these) ----

    [Fact]
    public void CoolerHeight_ExceedingCaseClearance_IsRejected()
    {
        // Feedback #5 (Phase 2 fix): a 165 mm tower cooler must not fit a 77 mm ITX case.
        var build = new BuildContext
        {
            Case = ComponentBuilder.New(Category.Case, "Tiny ITX")
                .Spec("MaxCoolerHeight", "77").Spec("SupportedMotherboards", "Mini-ITX")
        };
        Component cooler = ComponentBuilder.New(Category.Cooler, "Noctua NH-D15")
            .Spec("Height", "165").Spec("CpuSockets", "AM5, AM4, LGA1700");

        var result = _engine.CheckCompatibility(build, cooler);

        Assert.False(result.IsCompatible);
        Assert.Contains(result.Violations, v => v.Contains("Cooler height"));
    }

    [Fact]
    public void CoolerHeight_WithinCaseClearance_IsAccepted()
    {
        var build = new BuildContext
        {
            Case = ComponentBuilder.New(Category.Case, "Mid Tower")
                .Spec("MaxCoolerHeight", "170").Spec("SupportedMotherboards", "ATX")
        };
        Component cooler = ComponentBuilder.New(Category.Cooler, "Peerless Assassin")
            .Spec("Height", "155").Spec("CpuSockets", "AM5, AM4, LGA1700");

        Assert.True(_engine.CheckCompatibility(build, cooler).IsCompatible);
    }

    [Fact]
    public void CoolerHeight_MissingCaseSpec_SilentlyPasses()
    {
        // Consistent with the engine's dirty-data philosophy: no MaxCoolerHeight => skip the check.
        var build = new BuildContext
        {
            Case = ComponentBuilder.New(Category.Case, "Mystery Case").Spec("SupportedMotherboards", "ATX")
        };
        Component cooler = ComponentBuilder.New(Category.Cooler, "Noctua NH-D15").Spec("Height", "165");

        Assert.True(_engine.CheckCompatibility(build, cooler).IsCompatible);
    }

    [Fact]
    public void MissingSpec_ResultsIn_SilentPass()
    {
        // Design choice for dirty data: a missing Socket means the check is skipped entirely.
        var build = new BuildContext { Cpu = ComponentBuilder.New(Category.Cpu, "Mystery CPU") };
        Component mobo = ComponentBuilder.New(Category.Motherboard, "Some Board").Spec("Socket", "AM5");

        Assert.True(_engine.CheckCompatibility(build, mobo).IsCompatible);
    }
}
