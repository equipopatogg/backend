using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;

namespace SecurityTest;

/// <summary>C05 / ASVS 2.1.7 / API2: el registro, el cambio y el restablecimiento rechazan contraseñas filtradas o triviales.</summary>
public sealed class PasswordPolicyTests : IClassFixture<SecurityFactory>
{
    private readonly SecurityFactory _factory;

    public PasswordPolicyTests(SecurityFactory factory)
    {
        _factory = factory;
    }

    private Task<HttpResponseMessage> RegisterAsync(string password, string nickname) =>
        _factory.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new Dictionary<string, object?>
        {
            ["email"] = $"pp-{Guid.NewGuid():N}@example.com",
            ["password"] = password,
            ["nickname"] = nickname,
            ["accept_privacy"] = true,
            ["privacy_version"] = "2026-10-01"
        });

    private static async Task<string> CodeAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString()!;

    [Theory]
    [InlineData("password1234")]
    [InlineData("123456789012")]
    [InlineData("qwertyuiopas")]
    [InlineData("aaaaaaaaaaaaaaaa")]
    public async Task Register_WithACommonPassword_Returns422(string password)
    {
        var response = await RegisterAsync(password, $"p{Guid.NewGuid():N}"[..16]);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(response)).Should().Be("PASSWORD_COMPROMISED");
    }

    [Fact]
    public async Task Register_WithTheNicknameInsideThePassword_Returns422()
    {
        var nickname = $"rk{Guid.NewGuid():N}"[..12];
        var response = await RegisterAsync($"soy {nickname} y gano siempre", nickname);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(response)).Should().Be("PASSWORD_COMPROMISED");
    }

    [Fact]
    public async Task RejectedPassword_DoesNotCreateTheAccount()
    {
        var nickname = $"nc{Guid.NewGuid():N}"[..14];
        (await RegisterAsync("password1234", nickname)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // El apodo sigue libre: la cuenta no se creó a medias.
        (await RegisterAsync(Sec.Password, nickname)).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task ChangePassword_ToACommonOne_Returns422AndKeepsTheOld()
    {
        var user = await Sec.RegisterAsync(_factory);

        var response = await user.Client.PostAsJsonAsync("/api/v1/users/me/password", new Dictionary<string, object?>
        {
            ["current_password"] = user.Password,
            ["new_password"] = "password12345"
        });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(response)).Should().Be("PASSWORD_COMPROMISED");
        var login = await _factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new Dictionary<string, object?> { ["email"] = user.Email, ["password"] = user.Password });
        login.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetPassword_ToACommonOne_Returns422BeforeUsingTheToken()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/v1/auth/reset-password", new Dictionary<string, object?>
        {
            ["token"] = "token-que-no-existe-0000000000",
            ["new_password"] = "qwertyuiop123"
        });

        // Se valida la contraseña antes de consumir el token: una mala no gasta el enlace.
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(response)).Should().Be("PASSWORD_COMPROMISED");
    }

    [Fact]
    public async Task ErrorMessage_DoesNotEchoThePassword()
    {
        var response = await RegisterAsync("password1234", $"e{Guid.NewGuid():N}"[..14]);

        (await response.Content.ReadAsStringAsync()).Should().NotContain("password1234");
    }
}
