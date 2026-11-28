using System.IdentityModel.Tokens.Jwt;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MongoDB.Bson;
using Pactogg.Api.Infrastructure.Options;
using Pactogg.Api.Infrastructure.Security;
using Pactogg.Api.Modules.Auth.Domain;

namespace UnitTest;

/// <summary>AUTH-02/03: emisión del access token (JWT HS256) y del refresh token.</summary>
public sealed class JwtTokenServiceTests
{
    private const string Key = "clave-de-pruebas-unitarias-con-mas-de-32-bytes";

    private static JwtTokenService Service(string key = Key, int minutes = 15) =>
        new(Options.Create(new JwtOptions { SigningKey = key, AccessTokenMinutes = minutes }));

    private static User SomeUser() => new() { Id = ObjectId.GenerateNewId(), Nickname = "toño_gamer" };

    [Theory]
    [InlineData("")]
    [InlineData("corta")]
    [InlineData("1234567890123456789012345678901")]
    public void ShortSigningKey_IsRefused(string key)
    {
        var action = () => Service(key);

        action.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void AccessToken_CarriesSubjectNicknameIdAndAudience()
    {
        var user = SomeUser();

        var result = Service().CreateAccessToken(user);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(result.Token);

        token.Subject.Should().Be(user.Id.ToString());
        token.Claims.Should().Contain(claim => claim.Type == "nickname" && claim.Value == user.Nickname);
        token.Id.Should().NotBeNullOrWhiteSpace();
        token.Issuer.Should().Be("pactogg");
        token.Audiences.Should().Equal("pactogg-app");
        token.Header.Alg.Should().Be(SecurityAlgorithms.HmacSha256);
    }

    [Fact]
    public void AccessToken_ExpiresAfterConfiguredMinutes()
    {
        var before = DateTime.UtcNow;

        var result = Service(minutes: 15).CreateAccessToken(SomeUser());

        result.ExpiresAt.Should().BeCloseTo(before.AddMinutes(15), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void EachAccessToken_HasItsOwnId()
    {
        var service = Service();
        var user = SomeUser();

        var first = new JwtSecurityTokenHandler().ReadJwtToken(service.CreateAccessToken(user).Token).Id;
        var second = new JwtSecurityTokenHandler().ReadJwtToken(service.CreateAccessToken(user).Token).Id;

        first.Should().NotBe(second);
    }

    [Fact]
    public void AccessToken_OnlyValidatesWithTheSameKey()
    {
        var token = Service().CreateAccessToken(SomeUser()).Token;
        var handler = new JwtSecurityTokenHandler();
        TokenValidationParameters Parameters(string key) => new()
        {
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            ValidIssuer = "pactogg",
            ValidAudience = "pactogg-app"
        };

        handler.ValidateToken(token, Parameters(Key), out _).Should().NotBeNull();
        var forged = () => handler.ValidateToken(token, Parameters("otra-clave-distinta-tambien-de-mas-de-32-bytes"), out _);
        forged.Should().Throw<SecurityTokenException>();
    }

    [Fact]
    public void RefreshToken_IsUrlSafeRandom256Bits()
    {
        var service = Service();

        var tokens = Enumerable.Range(0, 50).Select(_ => service.CreateRefreshToken()).ToList();

        tokens.Should().OnlyHaveUniqueItems();
        tokens.Should().OnlyContain(token => token.Length == 43 && !token.Contains('+') && !token.Contains('/') && !token.Contains('='));
    }

    [Fact]
    public void RefreshTokenHash_IsDeterministicLowercaseSha256()
    {
        var service = Service();

        var hash = service.HashRefreshToken("token-de-ejemplo");

        hash.Should().MatchRegex("^[0-9a-f]{64}$");
        service.HashRefreshToken("token-de-ejemplo").Should().Be(hash);
        service.HashRefreshToken("token-de-ejemplo2").Should().NotBe(hash);
    }
}
