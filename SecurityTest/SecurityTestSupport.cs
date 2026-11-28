using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using IntegrationTest;
using Microsoft.AspNetCore.Hosting;

namespace SecurityTest;

/// <summary>API en memoria (mismos repositorios falsos que IntegrationTest) sin límite de peticiones,
/// para que un 429 no tape el código que cada prueba de seguridad quiere comprobar.</summary>
public sealed class SecurityFactory : PactoggWebFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("RateLimit:Enabled", "false");
    }
}

public sealed record SecUser(HttpClient Client, string Id, string Email, string Password, string Nickname, string AccessToken, string RefreshToken);

internal static class Sec
{
    public const string Password = "frase larga de seguridad";
    public const string SampleId = "000000000000000000000000";

    public static async Task<SecUser> RegisterAsync(PactoggWebFactory factory)
    {
        var client = factory.CreateClient();
        var nickname = $"s{Guid.NewGuid():N}"[..20];
        var email = $"sec-{Guid.NewGuid():N}@example.com";
        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new Dictionary<string, object?>
        {
            ["email"] = email,
            ["password"] = Password,
            ["nickname"] = nickname,
            ["accept_privacy"] = true,
            ["privacy_version"] = "2026-10-01"
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var data = await DataAsync(response);
        var access = data.GetProperty("access_token").GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        return new SecUser(client, data.GetProperty("user").GetProperty("id").GetString()!, email, Password, nickname, access,
            data.GetProperty("refresh_token").GetString()!);
    }

    public static async Task<(string Id, string Code)> CreateGroupAsync(HttpClient client, string name = "Escuadra")
    {
        var response = await client.PostAsJsonAsync("/api/v1/groups", new Dictionary<string, object?>
        {
            ["name"] = name,
            ["settings"] = new Dictionary<string, object?> { ["jurors"] = 1, ["consensus"] = 0.66, ["bond_options"] = new[] { 25, 50, 100 } }
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var data = await DataAsync(response);
        return (data.GetProperty("id").GetString()!, data.GetProperty("invite_code").GetString()!);
    }

    public static async Task JoinAsync(HttpClient client, string code)
    {
        var response = await client.PostAsJsonAsync("/api/v1/groups/join", new Dictionary<string, object?> { ["code"] = code });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    public static async Task<string> CreateContractAsync(HttpClient client, string groupId)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/groups/{groupId}/contracts", new Dictionary<string, object?>
        {
            ["game"] = "Valorant",
            ["condition"] = "Ganar tres partidas seguidas",
            ["reward"] = "Unos tacos al pastor",
            ["deadline"] = DateTimeOffset.UtcNow.AddDays(7).ToString("O"),
            ["bond_required"] = 25,
            ["target_type"] = "group",
            ["target_id"] = null,
            ["source"] = "manual"
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetString()!;
    }

    /// <summary>Grupo con dueño, 2 miembros de relleno (los retos piden 3) y un reto abierto.</summary>
    public static async Task<(SecUser Owner, string GroupId, string Code, string ContractId)> GroupWithContractAsync(PactoggWebFactory factory)
    {
        var owner = await RegisterAsync(factory);
        var (groupId, code) = await CreateGroupAsync(owner.Client);
        factory.PadMembers(groupId);
        var contractId = await CreateContractAsync(owner.Client, groupId);
        return (owner, groupId, code, contractId);
    }

    public static Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path, object? body = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        else if (method is "POST" or "PUT" or "PATCH")
        {
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        }

        return client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> RawJsonAsync(HttpClient client, string method, string path, string json) =>
        client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

    public static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
        json.TryGetProperty("data", out var data).Should().BeTrue($"se esperaba data y llegó {(int)response.StatusCode}: {json}");
        return data;
    }

    public static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var json = JsonDocument.Parse(text).RootElement;
        return json.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>La operación se negó (403/404), sin datos del recurso ni trazas internas.</summary>
    public static async Task ShouldBeDeniedAsync(HttpResponseMessage response, string because)
    {
        ((int)response.StatusCode).Should().BeOneOf(new[] { 403, 404 }, because);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain("\"data\"", because);
        body.Should().NotContain("   at ", "no se exponen trazas internas");
    }

    /// <summary>La escritura no se aplicó: nunca 2xx ni 5xx.</summary>
    public static void ShouldBeRejectedWrite(HttpResponseMessage response, string because)
    {
        var status = (int)response.StatusCode;
        status.Should().BeInRange(400, 499, because);
    }
}
