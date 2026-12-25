using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Recommendation.Tasks;
using Struct.DAL.Models;
using Struct.Tests.TestSupport;

namespace Struct.Tests;

public class CpuGraphicsTests
{
    private static Component Cpu(string name, string? socket)
    {
        var cpu = ComponentBuilder.New(Category.Cpu, name);
        if (socket != null) cpu.Spec("Socket", socket);
        return cpu;
    }

    [Theory]
    [InlineData("AMD Ryzen 5 8400F Tray", "AM5", false)]
    [InlineData("AMD Ryzen 5 7400", "AM5", true)]
    [InlineData("AMD Ryzen 9 9950X3D2", "AM5", true)]
    [InlineData("AMD Ryzen 5 5500GT", "AM4", true)]
    [InlineData("AMD Ryzen 3 3200G", "AM4", true)]
    [InlineData("AMD Ryzen 5 5500F", "AM4", false)]
    [InlineData("AMD Ryzen 7 5700", "AM4", false)]
    [InlineData("Intel Pentium G7400", "LGA1700", true)]
    [InlineData("Intel Core i5-14400F TRAY", "LGA1700", false)]
    [InlineData("Intel Core Ultra 5 250KF Plus Tray", "LGA1851", false)]
    [InlineData("Intel Core Ultra 5 250K Plus", "LGA1851", true)]
    [InlineData("AMD Ryzen Threadripper 9960X", "sTR5", false)]
    [InlineData("AMD Ryzen 7 7700", null, false)]
    public void IsReadFromTheVendorsNaming(string name, string? socket, bool graphics) =>
        Assert.Equal(graphics, CpuGraphics.Has(Cpu(name, socket)));

    [Fact]
    public void TaskFloors_AreCheckedPerField()
    {
        var parts = CatalogFactory.FullCoherentCatalog(); // 8 cores with graphics, 12 GB VRAM
        bool Passes(Category category, PartFloorSettings floors) => PartFloors.Passes(parts.First(c => c.Category == category), floors);

        Assert.True(Passes(Category.Cpu, new() { MinCpuCores = 8, RequireCpuGraphics = true }));
        Assert.False(Passes(Category.Cpu, new() { MinCpuCores = 9 }));
        Assert.False(PartFloors.Passes(Cpu("AMD Ryzen 5 7500F", "AM5"), new() { RequireCpuGraphics = true }));
        Assert.True(Passes(Category.Gpu, new() { MinGpuVramGb = 12 }));
        Assert.False(Passes(Category.Gpu, new() { MinGpuVramGb = 16 }));
    }
}
