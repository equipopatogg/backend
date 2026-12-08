using FluentAssertions;
using Pactogg.Api.Infrastructure.Moderation;

namespace UnitTest;

/// <summary>Gay, homosexual y similares no son groserías: no se mandan como tal a Comprehend.</summary>
public sealed class IdentityTermsTests
{
    [Theory]
    [InlineData("Kevin es gay", "Kevin es persona")]
    [InlineData("Reto para el más HOMOSEXUAL del grupo", "Reto para el más persona del grupo")]
    [InlineData("equipo LGBTQ+ y amigos gays", "equipo persona y amigos persona")]
    [InlineData("Lesbianas y bisexuales bienvenidas", "persona y persona bienvenidas")]
    public void IdentityWords_AreNeutralized(string text, string expected) =>
        IdentityTerms.Neutralize(text).Should().Be(expected);

    [Theory]
    [InlineData("Gana 3 partidas en Gaylord")]
    [InlineData("transmite la partida en Twitch")]
    [InlineData("Halo y Mortal Kombat")]
    public void OtherWords_AreLeftAlone(string text) =>
        IdentityTerms.Neutralize(text).Should().Be(text);
}
