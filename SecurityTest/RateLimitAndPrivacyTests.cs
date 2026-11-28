using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using IntegrationTest;
using Microsoft.AspNetCore.Hosting;

namespace SecurityTest;

/// <summary>Límites bajos solo para estas pruebas: así se ve el 429 sin mandar cientos de peticiones.</summary>
public sealed class LowLimitFactory : PactoggWebFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("RateLimit:NicknameCheckPermitLimit", "3");
        builder.UseSetting("RateLimit:LoginPermitLimit", "3");
        builder.UseSetting("RateLimit:DefaultPermitLimit", "5");
        builder.UseSetting("RateLimit:JoinPermitLimit", "2");
    }
}

/// <summary>OWASP API4: consumo sin límite. Cada política corta con 429, Retry-After y el formato estándar.</summary>
public sealed class RateLimitTests : IClassFixture<LowLimitFactory>
{
    private readonly LowLimitFactory _factory;

    public RateLimitTests(LowLimitFactory factory)
    {
        _factory = factory;
    }

    private static async Task ShouldBeRateLimitedAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        response.Headers.Contains("Retry-After").Should().BeTrue();
        (await Sec.CodeAsync(response)).Should().Be("RATE_LIMITED");
    }

    [Fact]
    public async Task NicknameCheck_IsLimitedPerIp()
    {
        using var client = _factory.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            (await client.GetAsync($"/api/v1/users/check-nickname?nickname=libre{i}")).StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
        }

        await ShouldBeRateLimitedAsync(await client.GetAsync("/api/v1/users/check-nickname?nickname=libre9"));
    }

    [Fact]
    public async Task Login_IsLimitedPerIpBeforeCheckingThePassword()
    {
        using var client = _factory.CreateClient();
        var body = new Dictionary<string, object?> { ["email"] = "fuerza-bruta@example.com", ["password"] = "intento" };
        for (var i = 0; i < 3; i++)
        {
            await client.PostAsJsonAsync("/api/v1/auth/login", body);
        }

        await ShouldBeRateLimitedAsync(await client.PostAsJsonAsync("/api/v1/auth/login", body));
    }

    [Fact]
    public async Task AuthenticatedCalls_AreLimitedPerUserNotGlobally()
    {
        var heavy = await Sec.RegisterAsync(_factory);
        var calm = await Sec.RegisterAsync(_factory);
        for (var i = 0; i < 5; i++)
        {
            await heavy.Client.GetAsync("/api/v1/notifications");
        }

        await ShouldBeRateLimitedAsync(await heavy.Client.GetAsync("/api/v1/notifications"));
        (await calm.Client.GetAsync("/api/v1/notifications")).StatusCode.Should().Be(HttpStatusCode.OK, "el límite es por persona");
    }

    [Fact]
    public async Task GuessingInviteCodes_IsLimited()
    {
        var user = await Sec.RegisterAsync(_factory);
        for (var i = 0; i < 2; i++)
        {
            await user.Client.PostAsJsonAsync("/api/v1/groups/join", new Dictionary<string, object?> { ["code"] = $"ADIVINA{i}" });
        }

        await ShouldBeRateLimitedAsync(await user.Client.PostAsJsonAsync("/api/v1/groups/join", new Dictionary<string, object?> { ["code"] = "ADIVINA9" }));
    }

    [Fact]
    public async Task HealthChecks_AreOutsideTheApiLimit()
    {
        using var client = _factory.CreateClient();
        for (var i = 0; i < 10; i++)
        {
            (await client.GetAsync("/health")).StatusCode.Should().Be(HttpStatusCode.OK, "Caddy consulta /health sin parar");
        }
    }
}

/// <summary>Privacidad (constitución §6, API3): los perfiles públicos no exponen correo ni datos internos, y solo se
/// ven entre personas que comparten grupo.</summary>
public sealed class ProfilePrivacyTests : IClassFixture<SecurityFactory>
{
    private readonly SecurityFactory _factory;

    public ProfilePrivacyTests(SecurityFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task StrangersProfile_IsNotVisible()
    {
        var a = await Sec.RegisterAsync(_factory);
        var b = await Sec.RegisterAsync(_factory);

        var response = await b.Client.GetAsync($"/api/v1/users/{a.Id}");

        await Sec.ShouldBeDeniedAsync(response, "sin grupo en común no se ve el perfil");
    }

    [Fact]
    public async Task GroupMatesProfile_HidesEmailAndSecrets()
    {
        var (owner, _, code, _) = await Sec.GroupWithContractAsync(_factory);
        var mate = await Sec.RegisterAsync(_factory);
        await Sec.JoinAsync(mate.Client, code);

        var response = await mate.Client.GetAsync($"/api/v1/users/{owner.Id}");
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().Contain(owner.Nickname);
        body.Should().NotContain(owner.Email).And.NotContain("password").And.NotContain("google_sub").And.NotContain("refresh");
    }

    [Fact]
    public async Task MemberList_DoesNotExposeEmails()
    {
        var (owner, groupId, code, _) = await Sec.GroupWithContractAsync(_factory);
        var mate = await Sec.RegisterAsync(_factory);
        await Sec.JoinAsync(mate.Client, code);

        var body = await mate.Client.GetStringAsync($"/api/v1/groups/{groupId}/members");

        body.Should().Contain(owner.Nickname).And.NotContain(owner.Email).And.NotContain("@example.com");
    }

    [Fact]
    public async Task NicknameCheck_DoesNotRevealWhoOwnsIt()
    {
        var user = await Sec.RegisterAsync(_factory);
        using var anonymous = _factory.CreateClient();

        var body = await anonymous.GetStringAsync($"/api/v1/users/check-nickname?nickname={user.Nickname}");

        body.Should().NotContain(user.Id).And.NotContain(user.Email);
    }

    [Fact]
    public async Task OwnProfile_ShowsEmailOnlyToItsOwner()
    {
        var user = await Sec.RegisterAsync(_factory);

        var body = await user.Client.GetStringAsync("/api/v1/users/me");

        body.Should().Contain(user.Email).And.NotContain("password_hash").And.NotContain("argon2");
    }
}
