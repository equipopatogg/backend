using FluentAssertions;

namespace SecurityTest;

/// <summary>Anti-IDOR (constitución §7, AGENTS §2): alguien que no es miembro no ve ni toca los recursos de un grupo
/// aunque conozca su id.</summary>
public sealed class GroupIdorTests : IClassFixture<SecurityFactory>
{
    private readonly SecurityFactory _factory;

    public GroupIdorTests(SecurityFactory factory)
    {
        _factory = factory;
    }

    private async Task<(string GroupId, SecUser Outsider)> ArrangeAsync()
    {
        var (_, groupId, _, _) = await Sec.GroupWithContractAsync(_factory);
        var outsider = await Sec.RegisterAsync(_factory);
        return (groupId, outsider);
    }

    [Theory]
    [InlineData("/api/v1/groups/{0}")]
    [InlineData("/api/v1/groups/{0}/members")]
    [InlineData("/api/v1/groups/{0}/members/me")]
    [InlineData("/api/v1/groups/{0}/contracts")]
    [InlineData("/api/v1/groups/{0}/tournaments")]
    public async Task Outsider_CannotReadGroupData(string template)
    {
        var (groupId, outsider) = await ArrangeAsync();

        var response = await outsider.Client.GetAsync(string.Format(template, groupId));

        await Sec.ShouldBeDeniedAsync(response, $"{template} es solo para miembros");
    }

    [Theory]
    [InlineData("/api/v1/groups/{0}/points/me")]
    [InlineData("/api/v1/groups/{0}/points/ranking")]
    [InlineData("/api/v1/groups/{0}/ranking")]
    [InlineData("/api/v1/groups/{0}/commitments")]
    [InlineData("/api/v1/groups/{0}/commitments/summary")]
    public async Task Outsider_CannotReadPointsOrCommitments(string template)
    {
        var (groupId, outsider) = await ArrangeAsync();

        var response = await outsider.Client.GetAsync(string.Format(template, groupId));

        await Sec.ShouldBeDeniedAsync(response, $"{template} expone puntos del grupo");
    }

    [Theory]
    [InlineData("/api/v1/groups/{0}/fame")]
    [InlineData("/api/v1/groups/{0}/shame")]
    [InlineData("/api/v1/groups/{0}/audit")]
    [InlineData("/api/v1/groups/{0}/reports")]
    public async Task Outsider_CannotReadFameShameAuditOrReports(string template)
    {
        var (groupId, outsider) = await ArrangeAsync();

        var response = await outsider.Client.GetAsync(string.Format(template, groupId));

        await Sec.ShouldBeDeniedAsync(response, $"{template} es información interna del grupo");
    }

    [Fact]
    public async Task Outsider_CannotCreateContractInsideTheGroup()
    {
        var (groupId, outsider) = await ArrangeAsync();

        var response = await Sec.SendAsync(outsider.Client, "POST", $"/api/v1/groups/{groupId}/contracts", new Dictionary<string, object?>
        {
            ["game"] = "Halo",
            ["condition"] = "Ganar una partida",
            ["reward"] = "Una pizza",
            ["deadline"] = DateTimeOffset.UtcNow.AddDays(3).ToString("O"),
            ["bond_required"] = 25,
            ["target_type"] = "group",
            ["target_id"] = null,
            ["source"] = "manual"
        });

        await Sec.ShouldBeDeniedAsync(response, "no se puede crear un reto en un grupo ajeno");
    }

    [Fact]
    public async Task Outsider_CannotUseTheAliasRouteToCreateContractInGroup()
    {
        var (groupId, outsider) = await ArrangeAsync();

        var response = await Sec.SendAsync(outsider.Client, "POST", "/api/v1/contracts", new Dictionary<string, object?>
        {
            ["group_id"] = groupId,
            ["game"] = "Halo",
            ["condition"] = "Ganar una partida",
            ["reward"] = "Una pizza",
            ["deadline"] = DateTimeOffset.UtcNow.AddDays(3).ToString("O"),
            ["bond_required"] = 25,
            ["target_type"] = "group",
            ["source"] = "manual"
        });

        Sec.ShouldBeRejectedWrite(response, "la ruta alias tampoco deja escribir en un grupo ajeno");
    }

    [Fact]
    public async Task Outsider_CannotCreateTournamentForTheGroup()
    {
        var (groupId, outsider) = await ArrangeAsync();

        var response = await Sec.SendAsync(outsider.Client, "POST", $"/api/v1/groups/{groupId}/tournaments", new Dictionary<string, object?>
        {
            ["name"] = "Copa ajena",
            ["game"] = "FIFA",
            ["entry_bond"] = 25
        });

        Sec.ShouldBeRejectedWrite(response, "no se organiza un torneo en nombre de otro grupo");
    }

    [Fact]
    public async Task Outsider_CannotRenameOrDeleteTheGroup()
    {
        var (groupId, outsider) = await ArrangeAsync();

        var rename = await Sec.SendAsync(outsider.Client, "PATCH", $"/api/v1/groups/{groupId}", new Dictionary<string, object?> { ["name"] = "Hackeado" });
        var delete = await outsider.Client.DeleteAsync($"/api/v1/groups/{groupId}");

        await Sec.ShouldBeDeniedAsync(rename, "renombrar es solo para administradores del grupo");
        await Sec.ShouldBeDeniedAsync(delete, "borrar es solo para el creador");
        var group = await _factory.Groups.GetByIdAsync(MongoDB.Bson.ObjectId.Parse(groupId), CancellationToken.None);
        group!.Name.Should().Be("Escuadra");
    }

    [Fact]
    public async Task Outsider_CannotRegenerateOrDisableTheInviteCode()
    {
        var (groupId, outsider) = await ArrangeAsync();

        var regenerate = await Sec.SendAsync(outsider.Client, "POST", $"/api/v1/groups/{groupId}/invite-code/regenerate");
        var disable = await Sec.SendAsync(outsider.Client, "PATCH", $"/api/v1/groups/{groupId}/invite-code", new Dictionary<string, object?> { ["active"] = false });

        await Sec.ShouldBeDeniedAsync(regenerate, "el código de invitación es del grupo");
        await Sec.ShouldBeDeniedAsync(disable, "el código de invitación es del grupo");
    }

    [Fact]
    public async Task Outsider_CannotChangeRolesOrExpelMembers()
    {
        var (owner, groupId, _, _) = await Sec.GroupWithContractAsync(_factory);
        var outsider = await Sec.RegisterAsync(_factory);

        var promote = await Sec.SendAsync(outsider.Client, "PATCH", $"/api/v1/groups/{groupId}/members/{outsider.Id}", new Dictionary<string, object?> { ["role"] = "admin" });
        var expel = await outsider.Client.DeleteAsync($"/api/v1/groups/{groupId}/members/{owner.Id}");

        await Sec.ShouldBeDeniedAsync(promote, "nadie se nombra administrador de un grupo ajeno");
        await Sec.ShouldBeDeniedAsync(expel, "nadie expulsa gente de un grupo ajeno");
    }

    [Fact]
    public async Task Outsider_CannotDeleteContentOfTheGroup()
    {
        var (_, groupId, _, contractId) = await Sec.GroupWithContractAsync(_factory);
        var outsider = await Sec.RegisterAsync(_factory);

        var response = await outsider.Client.DeleteAsync($"/api/v1/groups/{groupId}/content/contract/{contractId}");

        Sec.ShouldBeRejectedWrite(response, "la moderación de contenido es solo para administradores del grupo");
    }

    [Fact]
    public async Task GroupList_OnlyShowsMyGroups()
    {
        var (_, groupId, _, _) = await Sec.GroupWithContractAsync(_factory);
        var outsider = await Sec.RegisterAsync(_factory);

        var response = await outsider.Client.GetAsync("/api/v1/groups");

        response.IsSuccessStatusCode.Should().BeTrue();
        (await response.Content.ReadAsStringAsync()).Should().NotContain(groupId);
    }
}
