using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SecurityTest;

/// <summary>OWASP API8 / A03: inyección NoSQL por claves con "$" o ".", JSON mal formado, campos desconocidos y cuerpos
/// gigantes se rechazan antes de llegar a la lógica (NoSqlKeyValidationMiddleware y UnmappedMemberHandling.Disallow).</summary>
public sealed class InjectionAndPayloadTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public InjectionAndPayloadTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    private async Task ShouldBeInvalidInputAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Sec.CodeAsync(response)).Should().Be("INVALID_INPUT");
        (await response.Content.ReadAsStringAsync()).Should().NotContain("   at ");
    }

    [Theory]
    [InlineData("""{"email":{"$ne":null},"password":"x"}""")]
    [InlineData("""{"email":{"$gt":""},"password":{"$gt":""}}""")]
    [InlineData("""{"$where":"sleep(5000)","email":"a@b.com","password":"x"}""")]
    [InlineData("""{"email":"a@b.com","password":"x","profile.role":"admin"}""")]
    public async Task Login_WithOperatorOrDottedKeys_IsRejected(string json) =>
        await ShouldBeInvalidInputAsync(await Sec.RawJsonAsync(_client, "POST", "/api/v1/auth/login", json));

    [Theory]
    [InlineData("""{"email":"a@b.com","password":"frase larga de prueba","nickname":"toño","accept_privacy":true,"privacy_version":"2026-10-01","settings":{"$set":{"role":"admin"}}}""")]
    [InlineData("""{"items":[{"ok":1},{"$expr":{"$eq":[1,1]}}]}""")]
    [InlineData("""{"a":{"b":{"c":{"d":{"$regex":".*"}}}}}""")]
    public async Task DeeplyNestedOrArrayOperators_AreRejected(string json) =>
        await ShouldBeInvalidInputAsync(await Sec.RawJsonAsync(_client, "POST", "/api/v1/auth/register", json));

    [Theory]
    [InlineData("POST", "/api/v1/groups")]
    [InlineData("POST", "/api/v1/contracts")]
    [InlineData("PATCH", "/api/v1/users/me")]
    [InlineData("PUT", "/api/v1/contracts/000000000000000000000000/votes")]
    public async Task OperatorKeys_AreRejectedEvenBeforeAuthentication(string method, string path) =>
        await ShouldBeInvalidInputAsync(await Sec.RawJsonAsync(_client, method, path, """{"name":"x","$inc":{"points":1000}}"""));

    [Theory]
    [InlineData("{")]
    [InlineData("{\"email\":")]
    [InlineData("not json")]
    [InlineData("{\"email\":\"a@b.com\",}")]
    public async Task MalformedJson_IsRejectedWithStandardError(string json) =>
        await ShouldBeInvalidInputAsync(await Sec.RawJsonAsync(_client, "POST", "/api/v1/auth/login", json));

    [Fact]
    public async Task JsonBodyOverOneMegabyte_Returns413()
    {
        var json = "{\"email\":\"a@b.com\",\"password\":\"" + new string('a', 1024 * 1024 + 10) + "\"}";

        var response = await Sec.RawJsonAsync(_client, "POST", "/api/v1/auth/login", json);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await Sec.CodeAsync(response)).Should().Be("PAYLOAD_TOO_LARGE");
    }

    [Fact]
    public async Task OperatorValuesInsideStrings_AreJustText()
    {
        // "$" dentro de un valor no es una clave: llega como texto y la validación normal decide.
        var response = await Sec.RawJsonAsync(_client, "POST", "/api/v1/auth/login", """{"email":"no-es-correo","password":"$ne"}""");

        response.StatusCode.Should().NotBe(HttpStatusCode.BadRequest);
        ((int)response.StatusCode).Should().BeLessThan(500);
    }
}

/// <summary>Campos desconocidos y validación de entradas en los cuerpos (API3: asignación masiva).</summary>
public sealed class MassAssignmentTests : IClassFixture<SecurityFactory>
{
    private readonly SecurityFactory _factory;

    public MassAssignmentTests(SecurityFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("role", "admin")]
    [InlineData("email_verified", true)]
    [InlineData("status", "active")]
    [InlineData("points_balance", 999999)]
    public async Task Register_WithExtraPrivilegedFields_IsRejected(string field, object value)
    {
        using var client = _factory.CreateClient();
        var body = new Dictionary<string, object?>
        {
            ["email"] = $"extra-{Guid.NewGuid():N}@example.com",
            ["password"] = Sec.Password,
            ["nickname"] = $"x{Guid.NewGuid():N}"[..12],
            ["accept_privacy"] = true,
            ["privacy_version"] = "2026-10-01",
            [field] = value
        };

        var response = await Sec.SendAsync(client, "POST", "/api/v1/auth/register", body);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, $"{field} no se puede fijar desde el cliente");
    }

    [Fact]
    public async Task ProfileUpdate_CannotChangeEmailOrRole()
    {
        var user = await Sec.RegisterAsync(_factory);

        var response = await Sec.RawJsonAsync(user.Client, "PATCH", "/api/v1/users/me",
            """{"nickname":"nuevo_apodo","email":"otro@example.com","role":"admin"}""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var me = await user.Client.GetStringAsync("/api/v1/users/me");
        me.Should().Contain(user.Email).And.NotContain("otro@example.com");
    }

    [Fact]
    public async Task GroupCreation_CannotSetOwnerOrMemberCount()
    {
        var user = await Sec.RegisterAsync(_factory);

        var response = await Sec.RawJsonAsync(user.Client, "POST", "/api/v1/groups",
            """{"name":"Grupo","owner_id":"000000000000000000000000","member_count":500}""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("corta")]
    [InlineData("12345678901")]
    public async Task Register_WithShortPassword_Returns422(string password)
    {
        using var client = _factory.CreateClient();

        var response = await Sec.SendAsync(client, "POST", "/api/v1/auth/register", new Dictionary<string, object?>
        {
            ["email"] = $"pw-{Guid.NewGuid():N}@example.com",
            ["password"] = password,
            ["nickname"] = $"p{Guid.NewGuid():N}"[..12],
            ["accept_privacy"] = true,
            ["privacy_version"] = "2026-10-01"
        });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Theory]
    [InlineData("<script>")]
    [InlineData("a b")]
    [InlineData("ab")]
    [InlineData("robert');drop")]
    public async Task Register_WithUnsafeNickname_Returns422(string nickname)
    {
        using var client = _factory.CreateClient();

        var response = await Sec.SendAsync(client, "POST", "/api/v1/auth/register", new Dictionary<string, object?>
        {
            ["email"] = $"nk-{Guid.NewGuid():N}@example.com",
            ["password"] = Sec.Password,
            ["nickname"] = nickname,
            ["accept_privacy"] = true,
            ["privacy_version"] = "2026-10-01"
        });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Register_WithoutAcceptingPrivacy_IsRefused()
    {
        using var client = _factory.CreateClient();

        var response = await Sec.SendAsync(client, "POST", "/api/v1/auth/register", new Dictionary<string, object?>
        {
            ["email"] = $"np-{Guid.NewGuid():N}@example.com",
            ["password"] = Sec.Password,
            ["nickname"] = $"n{Guid.NewGuid():N}"[..12],
            ["accept_privacy"] = false,
            ["privacy_version"] = "2026-10-01"
        });

        ((int)response.StatusCode).Should().BeInRange(400, 499);
        response.StatusCode.Should().NotBe(HttpStatusCode.Created);
    }
}
