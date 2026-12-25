using System.Text.Json.Serialization;
using Struct.DAL.Models;

namespace Struct.BLL.Core.Compatibility;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ViolationCode
{
    Socket, CoolerSocket, MemoryType, MemoryFormat, MemorySlots, MemoryCapacity, Power, CoolerClass, GpuLength, CoolerHeight,
    BoardSize, NoGraphics
}

/// <param name="Slots">The parts that do not go together; the last one is the side that lacks something.</param>
/// <param name="Needs">What the first side needs; null for a rule about names (socket, memory type, board size).</param>
/// <param name="Has">What the last side has.</param>
public record Violation(ViolationCode Code, Category[] Slots, string Text, double? Needs = null, double? Has = null);
