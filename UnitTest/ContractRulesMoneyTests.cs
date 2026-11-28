using FluentAssertions;
using Pactogg.Api.Common;
using Pactogg.Api.Modules.Contracts;

namespace UnitTest;

/// <summary>CON-01 / 005-R10: sin dinero en retos; límites de la recompensa.</summary>
public sealed class ContractRulesMoneyTests
{
    [Theory]
    [InlineData("$")]
    [InlineData("€5 al ganador")]
    [InlineData("10 dólares")]
    [InlineData("5 dolares")]
    [InlineData("USD 20")]
    [InlineData("200 mxn")]
    [InlineData("£3")]
    public void ContainsMoney_DetectsCurrenciesAndSymbols(string text) =>
        ContractRules.ContainsMoney(text).Should().BeTrue();

    [Theory]
    [InlineData("Unos tacos al pastor")]
    [InlineData("Pizza para todos")]
    [InlineData("Ir a las pesas juntos")]
    [InlineData("Ver Eurovision")]
    [InlineData("Elegir el próximo juego")]
    public void ContainsMoney_IgnoresNormalRewards(string text) =>
        ContractRules.ContainsMoney(text).Should().BeFalse();

    [Fact]
    public void NormalizeReward_BoundaryLengthsAreAccepted()
    {
        ContractRules.NormalizeReward("abc").Should().Be("abc");
        ContractRules.NormalizeReward(new string('a', 80)).Should().HaveLength(80);
    }

    [Fact]
    public void NormalizeReward_LengthIsMeasuredAfterTrimming()
    {
        var tooShort = () => ContractRules.NormalizeReward("   ab   ");
        var tooLong = () => ContractRules.NormalizeReward(new string('a', 81));

        tooShort.Should().Throw<ApiException>();
        tooLong.Should().Throw<ApiException>();
    }

    [Fact]
    public void NormalizeReward_MoneyIsRejectedWith422()
    {
        var action = () => ContractRules.NormalizeReward("Te pago 100 pesos");

        var error = action.Should().Throw<ApiException>().Which;
        error.StatusCode.Should().Be(422);
        error.Message.Should().Contain("dinero");
    }
}
