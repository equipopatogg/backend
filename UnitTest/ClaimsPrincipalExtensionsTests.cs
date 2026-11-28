using System.Security.Claims;
using FluentAssertions;
using MongoDB.Bson;
using Pactogg.Api.Common;
using Pactogg.Api.Common.Extensions;

namespace UnitTest;

/// <summary>El usuario de cada petición sale del claim "sub" del JWT y debe ser un ObjectId.</summary>
public sealed class ClaimsPrincipalExtensionsTests
{
    private static ClaimsPrincipal With(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

    [Fact]
    public void ValidSubject_IsReturnedAsObjectId()
    {
        var id = ObjectId.GenerateNewId();

        var principal = With(new Claim("sub", id.ToString()));

        principal.GetRequiredUserId().Should().Be(id.ToString());
        principal.GetRequiredObjectId().Should().Be(id);
    }

    [Theory]
    [InlineData("usuario")]
    [InlineData("")]
    [InlineData("{\"$ne\":null}")]
    public void InvalidSubject_IsUnauthorized(string sub)
    {
        var action = () => With(new Claim("sub", sub)).GetRequiredUserId();

        action.Should().Throw<ApiException>().Which.StatusCode.Should().Be(401);
    }

    [Fact]
    public void MissingSubject_IsUnauthorized()
    {
        var action = () => With(new Claim("nickname", "toño")).GetRequiredObjectId();

        action.Should().Throw<ApiException>().Which.Code.Should().Be(ErrorCodes.Unauthorized);
    }
}
