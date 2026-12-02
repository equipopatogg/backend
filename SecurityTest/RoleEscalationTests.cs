using System.Net;
using FluentAssertions;
using MongoDB.Bson;

namespace SecurityTest;

/// <summary>OWASP API5 (autorización por función): un miembro normal no puede hacer acciones de administrador
/// ni de creador del grupo.</summary>
public sealed class RoleEscalationTests : IClassFixture<SecurityFactory>
{
    private readonly SecurityFactory _factory;

    public RoleEscalationTests(SecurityFactory factory)
    {
        _factory = factory;
    }

    private async Task<(SecUser Owner, SecUser Member, string GroupId, string ContractId)> ArrangeAsync()
    {
        var (owner, groupId, code, contractId) = await Sec.GroupWithContractAsync(_factory);
        var member = await Sec.RegisterAsync(_factory);
        await Sec.JoinAsync(member.Client, code);
        return (owner, member, groupId, contractId);
    }

    private static async Task ShouldBeForbiddenAsync(HttpResponseMessage response, string because)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, because);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("\"data\"");
    }

    [Fact]
    public async Task Member_CannotRenameTheGroup()
    {
        var (_, member, groupId, _) = await ArrangeAsync();

        var response = await Sec.SendAsync(member.Client, "PATCH", $"/api/v1/groups/{groupId}", new Dictionary<string, object?> { ["name"] = "Mío ahora" });

        await ShouldBeForbiddenAsync(response, "solo un administrador cambia el grupo");
        (await _factory.Groups.GetByIdAsync(ObjectId.Parse(groupId), CancellationToken.None))!.Name.Should().Be("Escuadra");
    }

    [Fact]
    public async Task Member_CannotDeleteTheGroup()
    {
        var (_, member, groupId, _) = await ArrangeAsync();

        var response = await member.Client.DeleteAsync($"/api/v1/groups/{groupId}");

        await ShouldBeForbiddenAsync(response, "solo el creador elimina el grupo");
        (await _factory.Groups.GetByIdAsync(ObjectId.Parse(groupId), CancellationToken.None)).Should().NotBeNull();
    }

    [Fact]
    public async Task Member_CannotRegenerateTheInviteCode()
    {
        var (_, member, groupId, _) = await ArrangeAsync();

        var response = await Sec.SendAsync(member.Client, "POST", $"/api/v1/groups/{groupId}/invite-code/regenerate");

        await ShouldBeForbiddenAsync(response, "el código lo administra el administrador");
    }

    [Fact]
    public async Task Member_CannotDisableTheInviteCode()
    {
        var (_, member, groupId, _) = await ArrangeAsync();

        var response = await Sec.SendAsync(member.Client, "PATCH", $"/api/v1/groups/{groupId}/invite-code", new Dictionary<string, object?> { ["active"] = false });

        await ShouldBeForbiddenAsync(response, "el código lo administra el administrador");
    }

    [Fact]
    public async Task Member_CannotPromoteThemselves()
    {
        var (_, member, groupId, _) = await ArrangeAsync();

        var response = await Sec.SendAsync(member.Client, "PATCH", $"/api/v1/groups/{groupId}/members/{member.Id}", new Dictionary<string, object?> { ["role"] = "admin" });

        await ShouldBeForbiddenAsync(response, "nadie se da permisos de administrador a sí mismo");
        _factory.Members.Find(ObjectId.Parse(groupId), ObjectId.Parse(member.Id))!.Role.Should().Be("member");
    }

    [Fact]
    public async Task Member_CannotExpelTheOwner()
    {
        var (owner, member, groupId, _) = await ArrangeAsync();

        var response = await member.Client.DeleteAsync($"/api/v1/groups/{groupId}/members/{owner.Id}");

        await ShouldBeForbiddenAsync(response, "solo un administrador expulsa");
        _factory.Members.Find(ObjectId.Parse(groupId), ObjectId.Parse(owner.Id)).Should().NotBeNull();
    }

    [Fact]
    public async Task Member_CannotReadTheAuditLog()
    {
        var (_, member, groupId, _) = await ArrangeAsync();

        var response = await member.Client.GetAsync($"/api/v1/groups/{groupId}/audit");

        await ShouldBeForbiddenAsync(response, "la auditoría es para administradores");
    }

    [Fact]
    public async Task Member_CannotListTheGroupReports()
    {
        var (_, member, groupId, _) = await ArrangeAsync();

        var response = await member.Client.GetAsync($"/api/v1/groups/{groupId}/reports");

        await ShouldBeForbiddenAsync(response, "los reportes los revisa un administrador");
    }

    [Fact]
    public async Task Member_CannotCancelSomeoneElsesContractAsAdmin()
    {
        var (_, member, _, contractId) = await ArrangeAsync();

        var response = await Sec.SendAsync(member.Client, "POST", $"/api/v1/contracts/{contractId}/cancel",
            new Dictionary<string, object?> { ["reason"] = "Quiero cancelarlo" });

        Sec.ShouldBeRejectedWrite(response, "la cancelación administrativa es para administradores");
        (await _factory.Contracts.GetByIdAsync(ObjectId.Parse(contractId), CancellationToken.None))!.Status.Should().NotBe("cancelled");
    }

    [Fact]
    public async Task Member_CannotEditOrDeleteSomeoneElsesContract()
    {
        var (_, member, _, contractId) = await ArrangeAsync();

        var edit = await Sec.SendAsync(member.Client, "PATCH", $"/api/v1/contracts/{contractId}",
            new Dictionary<string, object?> { ["version"] = 1, ["game"] = "Otro juego" });
        var delete = await member.Client.DeleteAsync($"/api/v1/contracts/{contractId}");

        Sec.ShouldBeRejectedWrite(edit, "solo el creador edita");
        Sec.ShouldBeRejectedWrite(delete, "solo el creador borra");
        (await _factory.Contracts.GetByIdAsync(ObjectId.Parse(contractId), CancellationToken.None))!.Game.Should().Be("Valorant");
    }

    [Fact]
    public async Task Member_CannotResolveTheVotingAsAdmin()
    {
        var (_, member, _, contractId) = await ArrangeAsync();

        var response = await Sec.SendAsync(member.Client, "POST", $"/api/v1/contracts/{contractId}/votes/resolve",
            new Dictionary<string, object?> { ["outcome"] = "fulfilled" });

        Sec.ShouldBeRejectedWrite(response, "el desempate es del administrador");
    }

    [Fact]
    public async Task Creator_CannotAcceptTheirOwnContract()
    {
        var (owner, _, _, contractId) = await ArrangeAsync();

        var response = await Sec.SendAsync(owner.Client, "POST", $"/api/v1/contracts/{contractId}/accept");

        Sec.ShouldBeRejectedWrite(response, "aceptar el propio reto permitiría ganarse la fianza solo");
    }
}
