using FluentAssertions;
using Pactogg.Api.Infrastructure.Moderation;

namespace UnitTest;

/// <summary>007-D3: lista local de términos en español antes de Comprehend.</summary>
public sealed class BlockedTermsMatcherTests
{
    [Theory]
    [InlineData("Pérez   GÓMEZ", "perez gomez")]
    [InlineData("t0nt0", "tonto")]
    [InlineData("b@$1c0", "basico")]
    [InlineData("  Año  nuevo ", "año nuevo")]
    public void Normalize_RemovesAccentsCaseLeetAndExtraSpaces(string input, string expected) =>
        BlockedTermsMatcher.Normalize(input).Should().Be(expected);

    [Theory]
    [InlineData("eres un tonto")]
    [InlineData("ERES UN TÓNTO")]
    [InlineData("eres un t0nt0")]
    [InlineData("son unos tontos")]
    [InlineData("tonto!!!")]
    public void Find_MatchesWholeWordWithVariants(string text) =>
        new BlockedTermsMatcher(["tonto"]).Find(text).Should().Equal("tonto");

    [Theory]
    [InlineData("tontolín del grupo")]
    [InlineData("atontonado")]
    [InlineData("la computadora nueva")]
    public void Find_DoesNotMatchInsideOtherWords(string text) =>
        new BlockedTermsMatcher(["tonto", "dora"]).Find(text).Should().BeEmpty();

    [Theory]
    [InlineData("qué mala onda")]
    [InlineData("qué mala-onda")]
    [InlineData("qué mala   onda")]
    public void Find_MultiWordTermsAllowAnySeparator(string text) =>
        new BlockedTermsMatcher(["mala onda"]).Find(text).Should().Equal("mala onda");

    [Fact]
    public void Find_KeepsEnieDistinctFromN()
    {
        var matcher = new BlockedTermsMatcher(["caña"]);

        matcher.Find("una caña").Should().Equal("caña");
        matcher.Find("una cana").Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Find_BlankTextHasNoMatches(string? text) =>
        new BlockedTermsMatcher(["tonto"]).Find(text).Should().BeEmpty();

    [Fact]
    public void EmptyOrBlankTermList_IsEmptyAndNeverMatches()
    {
        var matcher = new BlockedTermsMatcher(["", "   "]);

        matcher.IsEmpty.Should().BeTrue();
        matcher.Find("cualquier cosa").Should().BeEmpty();
    }

    [Fact]
    public void DuplicatedTerms_AreReportedOnce() =>
        new BlockedTermsMatcher(["Tonto", "tonto", "TÓNTO"]).Find("tonto").Should().Equal("tonto");
}
