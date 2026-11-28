using FluentAssertions;
using MongoDB.Bson;

namespace SecurityTest;

/// <summary>Anti-IDOR en retos, evidencias y votos: conocer el id de un reto no da acceso a él.</summary>
public sealed class ContractIdorTests : IClassFixture<SecurityFactory>
{
    private readonly SecurityFactory _factory;

    public ContractIdorTests(SecurityFactory factory)
    {
        _factory = factory;
    }

    private async Task<(string ContractId, SecUser Outsider)> ArrangeAsync()
    {
        var (_, _, _, contractId) = await Sec.GroupWithContractAsync(_factory);
        var outsider = await Sec.RegisterAsync(_factory);
        return (contractId, outsider);
    }

    private async Task<string> StatusOfAsync(string contractId) =>
        (await _factory.Contracts.GetByIdAsync(ObjectId.Parse(contractId), CancellationToken.None))!.Status;

    [Theory]
    [InlineData("/api/v1/contracts/{0}")]
    [InlineData("/api/v1/contracts/{0}/evidence")]
    [InlineData("/api/v1/contracts/{0}/votes/summary")]
    [InlineData("/api/v1/contracts/{0}/result")]
    public async Task Outsider_CannotReadTheContract(string template)
    {
        var (contractId, outsider) = await ArrangeAsync();

        var response = await outsider.Client.GetAsync(string.Format(template, contractId));

        await Sec.ShouldBeDeniedAsync(response, $"{template} es solo para el grupo del reto");
    }

    [Fact]
    public async Task Outsider_CannotAcceptTheContract()
    {
        var (contractId, outsider) = await ArrangeAsync();
        var before = await StatusOfAsync(contractId);

        var response = await Sec.SendAsync(outsider.Client, "POST", $"/api/v1/contracts/{contractId}/accept");

        Sec.ShouldBeRejectedWrite(response, "aceptar un reto ajeno cobraría fianza en un grupo que no es tuyo");
        (await StatusOfAsync(contractId)).Should().Be(before);
    }

    [Fact]
    public async Task Outsider_CannotRejectTheContract()
    {
        var (contractId, outsider) = await ArrangeAsync();
        var before = await StatusOfAsync(contractId);

        var response = await Sec.SendAsync(outsider.Client, "POST", $"/api/v1/contracts/{contractId}/reject");

        Sec.ShouldBeRejectedWrite(response, "rechazar es solo para el retado");
        (await StatusOfAsync(contractId)).Should().Be(before);
    }

    [Fact]
    public async Task Outsider_CannotEditTheContract()
    {
        var (contractId, outsider) = await ArrangeAsync();

        var response = await Sec.SendAsync(outsider.Client, "PATCH", $"/api/v1/contracts/{contractId}",
            new Dictionary<string, object?> { ["version"] = 1, ["game"] = "Otro juego" });

        Sec.ShouldBeRejectedWrite(response, "solo el creador edita su reto");
        (await _factory.Contracts.GetByIdAsync(ObjectId.Parse(contractId), CancellationToken.None))!.Game.Should().Be("Valorant");
    }

    [Fact]
    public async Task Outsider_CannotDeleteTheContract()
    {
        var (contractId, outsider) = await ArrangeAsync();
        var before = await StatusOfAsync(contractId);

        var response = await outsider.Client.DeleteAsync($"/api/v1/contracts/{contractId}");

        Sec.ShouldBeRejectedWrite(response, "solo el creador borra su reto");
        (await StatusOfAsync(contractId)).Should().Be(before);
    }

    [Fact]
    public async Task Outsider_CannotCancelTheContractAsAdmin()
    {
        var (contractId, outsider) = await ArrangeAsync();
        var before = await StatusOfAsync(contractId);

        var response = await Sec.SendAsync(outsider.Client, "POST", $"/api/v1/contracts/{contractId}/cancel",
            new Dictionary<string, object?> { ["reason"] = "Lo cancelo aunque no sea mío" });

        Sec.ShouldBeRejectedWrite(response, "cancelar es solo para administradores del grupo");
        (await StatusOfAsync(contractId)).Should().Be(before);
    }

    [Fact]
    public async Task Outsider_CannotUploadEvidence()
    {
        var (contractId, outsider) = await ArrangeAsync();

        var response = await Sec.SendAsync(outsider.Client, "POST", $"/api/v1/contracts/{contractId}/evidence",
            new Dictionary<string, object?> { ["type"] = "link", ["url"] = "https://youtube.com/watch?v=abc" });

        Sec.ShouldBeRejectedWrite(response, "solo el retado sube evidencia");
    }

    [Fact]
    public async Task Outsider_CannotVote()
    {
        var (contractId, outsider) = await ArrangeAsync();

        var response = await Sec.SendAsync(outsider.Client, "PUT", $"/api/v1/contracts/{contractId}/votes",
            new Dictionary<string, object?> { ["vote"] = "legit" });

        Sec.ShouldBeRejectedWrite(response, "solo los jurados asignados votan");
    }

    [Fact]
    public async Task Outsider_CannotResolveTheVoting()
    {
        var (contractId, outsider) = await ArrangeAsync();
        var before = await StatusOfAsync(contractId);

        var response = await Sec.SendAsync(outsider.Client, "POST", $"/api/v1/contracts/{contractId}/votes/resolve",
            new Dictionary<string, object?> { ["outcome"] = "fulfilled" });

        Sec.ShouldBeRejectedWrite(response, "decidir el resultado es del administrador del grupo");
        (await StatusOfAsync(contractId)).Should().Be(before);
    }

    [Theory]
    [InlineData("GET", "/api/v1/contracts/no-es-un-id")]
    [InlineData("GET", "/api/v1/contracts/000000000000000000000000")]
    [InlineData("POST", "/api/v1/contracts/000000000000000000000000/accept")]
    [InlineData("GET", "/api/v1/commitments/000000000000000000000000")]
    [InlineData("GET", "/api/v1/points/movements/000000000000000000000000")]
    [InlineData("GET", "/api/v1/matches/000000000000000000000000")]
    [InlineData("GET", "/api/v1/tournaments/000000000000000000000000")]
    public async Task UnknownOrMalformedIds_AreNotFoundWithoutLeakingDetails(string method, string path)
    {
        var user = await Sec.RegisterAsync(_factory);

        var response = await Sec.SendAsync(user.Client, method, path);

        ((int)response.StatusCode).Should().BeOneOf(new[] { 400, 403, 404, 422 }, $"{method} {path}");
        (await response.Content.ReadAsStringAsync()).Should().NotContain("   at ").And.NotContain("MongoDB");
    }

    [Fact]
    public async Task OtherUsersNotifications_CannotBeReadMarkedOrDeleted()
    {
        var (owner, _, _, _) = await Sec.GroupWithContractAsync(_factory);
        var outsider = await Sec.RegisterAsync(_factory);
        var someone = ObjectId.GenerateNewId().ToString();

        var mark = await Sec.SendAsync(outsider.Client, "PATCH", $"/api/v1/notifications/{someone}/read");
        var delete = await outsider.Client.DeleteAsync($"/api/v1/notifications/{someone}");
        var list = await outsider.Client.GetStringAsync("/api/v1/notifications");

        Sec.ShouldBeRejectedWrite(mark, "solo se marcan avisos propios");
        Sec.ShouldBeRejectedWrite(delete, "solo se borran avisos propios");
        list.Should().NotContain(owner.Id);
    }
}
