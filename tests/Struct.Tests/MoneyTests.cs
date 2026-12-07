using Struct.BLL.Core;

namespace Struct.Tests;

public class MoneyTests
{
    [Theory]
    [InlineData(9650, "9 650 zł")]
    [InlineData(531.69, "531,69 zł")]
    [InlineData(6445.4, "6 445,40 zł")]
    public void Zl_GroupsThousands_AndShowsGroszeOnlyWhenNotWhole(decimal amount, string expected) =>
        Assert.Equal(expected, Money.Zl(amount));
}
