using System.Reflection;
using FluentAssertions;
using Pactogg.Api.Common;

namespace UnitTest;

/// <summary>Formato de errores estándar: cada fábrica fija el código HTTP y el código de negocio correctos.</summary>
public sealed class ApiErrorTests
{
    [Fact]
    public void Factories_MapToTheirHttpStatus()
    {
        ApiException.BadRequest("X", "m").StatusCode.Should().Be(400);
        ApiException.Unauthorized().StatusCode.Should().Be(401);
        ApiException.PaymentRequired("X", "m").StatusCode.Should().Be(402);
        ApiException.Forbidden("X", "m").StatusCode.Should().Be(403);
        ApiException.NotFound().StatusCode.Should().Be(404);
        ApiException.Conflict("X", "m").StatusCode.Should().Be(409);
        ApiException.PayloadTooLarge("m").StatusCode.Should().Be(413);
        ApiException.Unprocessable("X", "m").StatusCode.Should().Be(422);
        ApiException.TooManyRequests().StatusCode.Should().Be(429);
        ApiException.ServiceUnavailable("X", "m").StatusCode.Should().Be(503);
    }

    [Fact]
    public void DefaultCodes_AreTheStandardOnes()
    {
        ApiException.Unauthorized().Code.Should().Be(ErrorCodes.Unauthorized);
        ApiException.NotFound().Code.Should().Be(ErrorCodes.NotFound);
        ApiException.TooManyRequests().Code.Should().Be(ErrorCodes.RateLimited);
        ApiException.PayloadTooLarge("m").Code.Should().Be(ErrorCodes.PayloadTooLarge);
    }

    [Fact]
    public void Details_AndMessage_ArePreserved()
    {
        var details = new { field = "name" };

        var error = ApiException.Unprocessable(ErrorCodes.ValidationError, "Nombre inválido.", details);

        error.Message.Should().Be("Nombre inválido.");
        error.Details.Should().BeSameAs(details);
    }

    [Fact]
    public void RetryAfter_IsOptional()
    {
        ApiException.TooManyRequests().RetryAfterSeconds.Should().BeNull();
        new ApiException(429, ErrorCodes.RateLimited, "m") { RetryAfterSeconds = 30 }.RetryAfterSeconds.Should().Be(30);
    }

    [Fact]
    public void ErrorCodes_AreUniqueUpperSnakeCase()
    {
        var codes = typeof(ErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToList();

        codes.Should().NotBeEmpty();
        codes.Should().OnlyHaveUniqueItems();
        codes.Should().OnlyContain(code => System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Z][A-Z0-9_]*$"));
    }
}
