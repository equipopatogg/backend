using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Pactogg.Api.Infrastructure.Options;

namespace SecurityTest;

/// <summary>AUTH-02 / OWASP API2: el JWT se valida con firma, emisor, audiencia, vigencia y jti.
/// Los tokens se arman aquí con la misma clave de la API para que solo cambie el campo que se prueba.</summary>
public sealed class JwtTamperingTests : IClassFixture<SecurityFactory>
{
    private readonly SecurityFactory _factory;

    public JwtTamperingTests(SecurityFactory factory)
    {
        _factory = factory;
    }

    private string SigningKey => _factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value.SigningKey;

    private string Token(
        string sub,
        string? key = null,
        string issuer = "pactogg",
        string audience = "pactogg-app",
        DateTime? notBefore = null,
        DateTime? expires = null,
        bool withJti = true,
        string algorithm = SecurityAlgorithms.HmacSha256)
    {
        var claims = new List<Claim> { new(JwtRegisteredClaimNames.Sub, sub), new("nickname", "prueba") };
        if (withJti)
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")));
        }

        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key ?? SigningKey)), algorithm);
        var now = DateTime.UtcNow;
        var token = new JwtSecurityToken(issuer, audience, claims, notBefore ?? now.AddMinutes(-1), expires ?? now.AddMinutes(10), credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task<HttpStatusCode> CallMeAsync(string token, string scheme = "Bearer")
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(scheme, token);
        using var response = await client.GetAsync("/api/v1/users/me");
        return response.StatusCode;
    }

    [Fact]
    public async Task WellFormedToken_ForExistingUser_IsAccepted()
    {
        var user = await Sec.RegisterAsync(_factory);

        (await CallMeAsync(Token(user.Id))).Should().Be(HttpStatusCode.OK, "control: el armado del token es correcto");
    }

    [Fact]
    public async Task ExpiredToken_IsRejected()
    {
        var user = await Sec.RegisterAsync(_factory);
        var past = DateTime.UtcNow.AddMinutes(-10);

        (await CallMeAsync(Token(user.Id, notBefore: past.AddMinutes(-15), expires: past))).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task NotYetValidToken_IsRejected()
    {
        var user = await Sec.RegisterAsync(_factory);
        var future = DateTime.UtcNow.AddMinutes(10);

        (await CallMeAsync(Token(user.Id, notBefore: future, expires: future.AddMinutes(10)))).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task WrongIssuer_IsRejected()
    {
        var user = await Sec.RegisterAsync(_factory);

        (await CallMeAsync(Token(user.Id, issuer: "otro-emisor"))).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task WrongAudience_IsRejected()
    {
        var user = await Sec.RegisterAsync(_factory);

        (await CallMeAsync(Token(user.Id, audience: "otra-app"))).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenSignedWithAnotherKey_IsRejected()
    {
        var user = await Sec.RegisterAsync(_factory);

        // Clave armada en tiempo de ejecución: no es un secreto, solo una firma distinta a la de la API.
        var otherKey = string.Concat(Enumerable.Repeat("otra-firma-", 6));
        (await CallMeAsync(Token(user.Id, key: otherKey)))
            .Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenWithoutJti_IsRejected()
    {
        var user = await Sec.RegisterAsync(_factory);

        (await CallMeAsync(Token(user.Id, withJti: false))).Should().Be(HttpStatusCode.Unauthorized, "sin jti no se podría revocar");
    }

    [Fact]
    public async Task UnsignedAlgNoneToken_IsRejected()
    {
        var user = await Sec.RegisterAsync(_factory);
        static string Part(string json) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(json));
        var exp = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var unsigned = Part("{\"alg\":\"none\",\"typ\":\"JWT\"}") + "." +
            Part($"{{\"sub\":\"{user.Id}\",\"jti\":\"x\",\"iss\":\"pactogg\",\"aud\":\"pactogg-app\",\"exp\":{exp}}}") + ".";

        (await CallMeAsync(unsigned)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ChangingTheSubjectOfARealToken_BreaksTheSignature()
    {
        var victim = await Sec.RegisterAsync(_factory);
        var attacker = await Sec.RegisterAsync(_factory);
        var parts = attacker.AccessToken.Split('.');
        var payload = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(parts[1])).Replace(attacker.Id, victim.Id);
        var tampered = $"{parts[0]}.{Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(payload))}.{parts[2]}";

        (await CallMeAsync(tampered)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task NonObjectIdSubject_IsRejected() =>
        (await CallMeAsync(Token("admin"))).Should().Be(HttpStatusCode.Unauthorized);

    [Theory]
    [InlineData("Basic")]
    [InlineData("Token")]
    public async Task OnlyTheBearerSchemeIsAccepted(string scheme)
    {
        var user = await Sec.RegisterAsync(_factory);

        (await CallMeAsync(user.AccessToken, scheme)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenInQueryString_IsIgnored()
    {
        var user = await Sec.RegisterAsync(_factory);
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync($"/api/v1/users/me?access_token={user.AccessToken}");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "un token en la URL queda en logs y en el historial");
    }

    [Fact]
    public async Task AccessToken_IsRevokedRightAfterLogout()
    {
        var user = await Sec.RegisterAsync(_factory);

        var logout = await Sec.SendAsync(user.Client, "POST", "/api/v1/auth/logout",
            new Dictionary<string, object?> { ["refresh_token"] = user.RefreshToken });

        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await CallMeAsync(user.AccessToken)).Should().Be(HttpStatusCode.Unauthorized, "el jti quedó revocado aunque no haya caducado");
    }
}
