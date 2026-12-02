using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace SecurityTest;

/// <summary>AUTH-01..04: credenciales, rotación del refresh token, detección de reuso y cierre de sesión.</summary>
public sealed class SessionSecurityTests : IClassFixture<SecurityFactory>
{
    private readonly SecurityFactory _factory;

    public SessionSecurityTests(SecurityFactory factory)
    {
        _factory = factory;
    }

    private Task<HttpResponseMessage> RefreshAsync(string token) =>
        _factory.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh", new Dictionary<string, object?> { ["refresh_token"] = token });

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new Dictionary<string, object?> { ["email"] = email, ["password"] = password });

    [Fact]
    public async Task WrongPassword_AndUnknownEmail_GiveTheSameAnswer()
    {
        var user = await Sec.RegisterAsync(_factory);

        var wrong = await LoginAsync(user.Email, "contraseña equivocada");
        var unknown = await LoginAsync($"nadie-{Guid.NewGuid():N}@example.com", "contraseña equivocada");

        wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        unknown.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Sec.CodeAsync(wrong)).Should().Be("INVALID_CREDENTIALS").And.Be(await Sec.CodeAsync(unknown));
    }

    [Fact]
    public async Task RepeatedFailures_LockTheAccountEvenWithTheRightPassword()
    {
        var user = await Sec.RegisterAsync(_factory);
        for (var i = 0; i < 5; i++)
        {
            (await LoginAsync(user.Email, "contraseña equivocada")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        var locked = await LoginAsync(user.Email, user.Password);

        locked.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task LoginResponse_NeverIncludesThePasswordOrItsHash()
    {
        var user = await Sec.RegisterAsync(_factory);

        var response = await LoginAsync(user.Email, user.Password);
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().NotContain(user.Password).And.NotContain("argon2").And.NotContain("password_hash");
    }

    [Fact]
    public async Task AuthResponses_AreNotCached()
    {
        var user = await Sec.RegisterAsync(_factory);

        var response = await LoginAsync(user.Email, user.Password);

        response.Headers.CacheControl!.NoStore.Should().BeTrue("los tokens no deben quedar en cachés intermedias");
    }

    [Fact]
    public async Task RefreshToken_RotatesAndTheOldOneStopsWorking()
    {
        var user = await Sec.RegisterAsync(_factory);

        var first = await RefreshAsync(user.RefreshToken);
        var reused = await RefreshAsync(user.RefreshToken);

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Sec.DataAsync(first)).GetProperty("refresh_token").GetString().Should().NotBe(user.RefreshToken);
        reused.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReusingARotatedToken_RevokesTheWholeFamily()
    {
        var user = await Sec.RegisterAsync(_factory);
        var rotated = await RefreshAsync(user.RefreshToken);
        var current = (await Sec.DataAsync(rotated)).GetProperty("refresh_token").GetString()!;

        (await RefreshAsync(user.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await RefreshAsync(current)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, "un refresh robado cierra todas las sesiones");
    }

    [Theory]
    [InlineData("token-inventado")]
    [InlineData("")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.e30.x")]
    public async Task UnknownRefreshToken_IsRejected(string token)
    {
        var response = await RefreshAsync(token);

        ((int)response.StatusCode).Should().BeOneOf(new[] { 401, 422 });
        (await response.Content.ReadAsStringAsync()).Should().NotContain("access_token");
    }

    [Fact]
    public async Task Logout_RevokesTheRefreshToken()
    {
        var user = await Sec.RegisterAsync(_factory);

        (await user.Client.PostAsJsonAsync("/api/v1/auth/logout", new Dictionary<string, object?> { ["refresh_token"] = user.RefreshToken }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await RefreshAsync(user.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task LogoutEverywhere_ClosesOtherDevices()
    {
        var user = await Sec.RegisterAsync(_factory);
        var other = await LoginAsync(user.Email, user.Password);
        var otherRefresh = (await Sec.DataAsync(other)).GetProperty("refresh_token").GetString()!;

        (await user.Client.PostAsJsonAsync("/api/v1/auth/logout", new Dictionary<string, object?> { ["all"] = true }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await RefreshAsync(otherRefresh)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_CannotRevokeSomeoneElsesRefreshToken()
    {
        var victim = await Sec.RegisterAsync(_factory);
        var attacker = await Sec.RegisterAsync(_factory);

        await attacker.Client.PostAsJsonAsync("/api/v1/auth/logout", new Dictionary<string, object?> { ["refresh_token"] = victim.RefreshToken });

        (await RefreshAsync(victim.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.OK, "solo se cierran sesiones propias");
    }

    [Fact]
    public async Task DeletedAccount_CannotLogInOrRefresh()
    {
        var user = await Sec.RegisterAsync(_factory);

        var delete = await Sec.SendAsync(user.Client, "DELETE", "/api/v1/users/me",
            new Dictionary<string, object?> { ["password"] = user.Password, ["confirm"] = "ELIMINAR" });

        delete.IsSuccessStatusCode.Should().BeTrue(await delete.Content.ReadAsStringAsync());
        (await LoginAsync(user.Email, user.Password)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await RefreshAsync(user.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
