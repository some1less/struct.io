using System.Globalization;

namespace Struct.BLL.Core;

public static class Money
{
    private static readonly NumberFormatInfo Format = new() { NumberGroupSeparator = " ", NumberDecimalSeparator = "," };

    /// <summary>"9 650 zł", "531,69 zł": same text on every machine.</summary>
    public static string Zl(decimal amount) => amount.ToString(amount % 1 == 0 ? "#,##0" : "#,##0.00", Format) + " zł";
}
