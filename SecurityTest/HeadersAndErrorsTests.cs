using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SecurityTest;

/// <summary>OWASP API8 (configuración): cabeceras de seguridad en todo tipo de respuesta, errores sin detalles internos
/// y request id controlado por el servidor.</summary>
public sealed class HeadersAndErrorsTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public HeadersAndErrorsTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/api/v1/users/me")]
    [InlineData("/api/v1/ruta-que-no-existe")]
    public async Task SecurityHeaders_AreSentOnSuccessErrorAndNotFound(string path)
    {
        var response = await _client.GetAsync(path);

        response.Headers.GetValues("X-Content-Type-Options").Should().ContainSingle("nosniff");
        response.Headers.GetValues("X-Frame-Options").Should().ContainSingle("DENY");
        response.Headers.GetValues("Referrer-Policy").Should().ContainSingle("no-referrer");
        response.Headers.GetValues("Cross-Origin-Opener-Policy").Should().ContainSingle("same-origin");
    }

    [Fact]
    public async Task ContentSecurityPolicy_DeniesEverythingForTheApi()
    {
        var response = await _client.GetAsync("/health");

        var csp = string.Join(";", response.Headers.GetValues("Content-Security-Policy"));
        csp.Should().Contain("default-src 'none'").And.Contain("frame-ancestors 'none'");
    }

    [Fact]
    public async Task PermissionsPolicy_DisablesCameraMicrophoneAndLocation()
    {
        var response = await _client.GetAsync("/health");

        var policy = string.Join(",", response.Headers.GetValues("Permissions-Policy"));
        policy.Should().Contain("camera=()").And.Contain("microphone=()").And.Contain("geolocation=()");
    }

    [Fact]
    public async Task UnauthorizedError_UsesTheStandardFormatWithRequestId()
    {
        var response = await _client.GetAsync("/api/v1/users/me");
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        body.Should().Contain("\"code\"").And.Contain("\"message\"").And.Contain("\"request_id\"");
        body.Should().NotContain("   at ").And.NotContain("Exception").And.NotContain("Microsoft.");
    }

    [Fact]
    public async Task ValidRequestId_IsEchoed()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("X-Request-Id", "req-abc_123.prueba");

        var response = await _client.SendAsync(request);

        response.Headers.GetValues("X-Request-Id").Should().ContainSingle("req-abc_123.prueba");
    }

    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("id con espacios")]
    [InlineData("id%0d%0aSet-Cookie:x=1")]
    public async Task UnsafeRequestId_IsReplacedByTheServer(string incoming)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.TryAddWithoutValidation("X-Request-Id", incoming);

        var response = await _client.SendAsync(request);

        response.Headers.GetValues("X-Request-Id").Single().Should().NotBe(incoming).And.MatchRegex("^[A-Za-z0-9._-]{1,128}$");
    }

    [Fact]
    public async Task OversizedRequestId_IsReplacedByTheServer()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("X-Request-Id", new string('a', 200));

        var response = await _client.SendAsync(request);

        response.Headers.GetValues("X-Request-Id").Single().Length.Should().BeLessThanOrEqualTo(128);
    }

    [Fact]
    public async Task UnsupportedMethod_DoesNotRevealTheStack()
    {
        var response = await _client.SendAsync(new HttpRequestMessage(HttpMethod.Put, "/api/v1/users/check-nickname"));

        // Deny-by-default: sin sesión la política de respaldo responde 401 antes de revelar qué métodos existen.
        ((int)response.StatusCode).Should().BeOneOf(new[] { 401, 404, 405 });
        (await response.Content.ReadAsStringAsync()).Should().NotContain("   at ");
    }

    [Fact]
    public async Task Root_ExposesOnlyServiceNameVersionAndStatus()
    {
        var body = await _client.GetStringAsync("/");

        body.Should().Contain("PactoGG API").And.Contain("\"version\"");
        body.Should().NotContain("mongodb").And.NotContain("redis").And.NotContain("Development");
    }

    [Fact]
    public async Task CorsIsClosedForUnknownOrigins()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/auth/login");
        request.Headers.Add("Origin", "https://sitio-malicioso.example");
        request.Headers.Add("Access-Control-Request-Method", "POST");

        var response = await _client.SendAsync(request);

        response.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse("ningún origen desconocido puede llamar la API desde un navegador");
    }
}
