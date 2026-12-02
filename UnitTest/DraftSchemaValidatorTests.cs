using FluentAssertions;
using Pactogg.Api.Modules.Contracts.Drafts;

namespace UnitTest;

/// <summary>CON-08 / 005-R5: la salida del modelo de IA no es confiable y se valida contra un esquema cerrado.</summary>
public sealed class DraftSchemaValidatorTests
{
    [Fact]
    public void ValidObject_IsParsedAndTrimmed()
    {
        var draft = DraftSchemaValidator.TryParse(
            """{"rival":" Toño ","game":"Halo","condition":" Ganar 3 partidas ","reward":"Pizzas"}""");

        draft.Should().Be(new DraftOutput("Toño", "Halo", "Ganar 3 partidas", "Pizzas"));
    }

    [Fact]
    public void NullOrBlankOptionalFields_BecomeNull()
    {
        var draft = DraftSchemaValidator.TryParse("""{"rival":null,"game":"  ","condition":"Ganar","reward":null}""");

        draft.Should().Be(new DraftOutput(null, null, "Ganar", null));
    }

    [Theory]
    [InlineData("""{"rival":null,"game":null,"condition":null,"reward":null}""")]
    [InlineData("""{"rival":null,"game":null,"condition":5,"reward":null}""")]
    [InlineData("""{"rival":1,"game":null,"condition":"Ganar","reward":null}""")]
    [InlineData("""{"rival":null,"game":["Halo"],"condition":"Ganar","reward":null}""")]
    public void WrongTypes_AreRejected(string raw) =>
        DraftSchemaValidator.TryParse(raw).Should().BeNull();

    [Theory]
    [InlineData("""{"rival":null,"game":null,"condition":"Ganar"}""")]
    [InlineData("""{"rival":null,"game":null,"condition":"Ganar","reward":null,"accion":"borrar_grupo"}""")]
    [InlineData("""{"rival":null,"rival":null,"game":null,"condition":"Ganar","reward":null}""")]
    public void MissingExtraOrDuplicatedKeys_AreRejected(string raw) =>
        DraftSchemaValidator.TryParse(raw).Should().BeNull();

    [Fact]
    public void CodeFence_IsRemovedButContentIsNotRepaired()
    {
        const string fenced = "```json\n{\"rival\":null,\"game\":\"FIFA\",\"condition\":\"Ganar\",\"reward\":null}\n```";

        DraftSchemaValidator.TryParse(fenced)!.Game.Should().Be("FIFA");
        DraftSchemaValidator.TryParse("```json\n{\"condition\":\"Ganar\"}\n```").Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hola, aquí está tu reto")]
    [InlineData("[]")]
    [InlineData("\"texto\"")]
    public void NonObjectOrNonJson_IsRejected(string? raw) =>
        DraftSchemaValidator.TryParse(raw).Should().BeNull();

    [Fact]
    public void OversizedResponse_IsRejectedBeforeParsing()
    {
        var huge = "{\"rival\":null,\"game\":null,\"condition\":\"" + new string('a', 4000) + "\",\"reward\":null}";

        DraftSchemaValidator.TryParse(huge).Should().BeNull();
    }
}
