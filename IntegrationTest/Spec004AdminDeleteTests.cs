using System.Net;
using FluentAssertions;
using MongoDB.Bson;
using Xunit;

namespace IntegrationTest;

/// <summary>CON-10: un administrador elimina del historial un reto ya terminado, aunque se haya cumplido.</summary>
public sealed class Spec004AdminDeleteTests : IClassFixture<PactoggWebFactory>
{
    private readonly PactoggWebFactory _factory;

    public Spec004AdminDeleteTests(PactoggWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CON10_AdminDeletesFulfilledContract_ItDisappears_PointsStay()
    {
        var (admin, _) = await Api.RegisterAsync(_factory);
        var (challenger, _) = await Api.RegisterAsync(_factory);
        var (doer, doerUser) = await Api.RegisterAsync(_factory);
        var (groupId, code) = await Api.CreateGroupAsync(admin);
        await Api.JoinAsync(challenger, code);
        await Api.JoinAsync(doer, code);

        var contractId = await Api.CreateContractAsync(challenger, groupId, doerUser.Id);
        _factory.Contracts.Get(ObjectId.Parse(contractId)).Status = "fulfilled";
        var ledgerBefore = _factory.Ledger.Entries.Count;

        var notAdmin = await challenger.PostAsync($"/api/v1/contracts/{contractId}/delete", null);
        notAdmin.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Api.Code(notAdmin)).Should().Be("NOT_GROUP_ADMIN");

        (await admin.PostAsync($"/api/v1/contracts/{contractId}/delete", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.GetAsync($"/api/v1/contracts/{contractId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Api.Data(await admin.GetAsync($"/api/v1/groups/{groupId}/contracts"))).EnumerateArray()
            .Should().NotContain(x => x.GetProperty("id").GetString() == contractId);
        (await Api.Data(await admin.GetAsync($"/api/v1/groups/{groupId}/fame"))).ToString().Should().NotContain(contractId);
        _factory.Ledger.Entries.Count.Should().Be(ledgerBefore, "eliminar no mueve puntos");
        (await admin.PostAsync($"/api/v1/contracts/{contractId}/delete", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var audit = await Api.Data(await admin.GetAsync($"/api/v1/groups/{groupId}/audit"));
        audit.EnumerateArray().Should().Contain(x => x.GetProperty("action").GetString() == "contract.deleted_by_admin");
    }

    [Theory]
    [InlineData("open")]
    [InlineData("in_progress")]
    [InlineData("voting")]
    public async Task CON10_AdminDeletesActiveContract_ItIsCancelledAndDisappears(string status)
    {
        var (admin, _) = await Api.RegisterAsync(_factory);
        var (challenger, _) = await Api.RegisterAsync(_factory);
        var (doer, doerUser) = await Api.RegisterAsync(_factory);
        var (groupId, code) = await Api.CreateGroupAsync(admin);
        await Api.JoinAsync(challenger, code);
        await Api.JoinAsync(doer, code);
        var contractId = await Api.CreateContractAsync(challenger, groupId, doerUser.Id);
        _factory.Contracts.Get(ObjectId.Parse(contractId)).Status = status;

        (await admin.PostAsync($"/api/v1/contracts/{contractId}/delete", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.GetAsync($"/api/v1/contracts/{contractId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var stored = _factory.Contracts.Get(ObjectId.Parse(contractId));
        stored.Status.Should().Be("cancelled", "se cancela con devolución antes de quitarlo");
        stored.ClosedReason.Should().Be("deleted_by_admin");
        stored.DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task CON10_OutsiderCannotDelete()
    {
        var (admin, _) = await Api.RegisterAsync(_factory);
        var (rival, rivalUser) = await Api.RegisterAsync(_factory);
        var (outsider, _) = await Api.RegisterAsync(_factory);
        var (groupId, code) = await Api.CreateGroupAsync(admin);
        var (third, _) = await Api.RegisterAsync(_factory);
        await Api.JoinAsync(rival, code);
        await Api.JoinAsync(third, code);
        var contractId = await Api.CreateContractAsync(admin, groupId, rivalUser.Id);
        _factory.Contracts.Get(ObjectId.Parse(contractId)).Status = "expired";

        (await outsider.PostAsync($"/api/v1/contracts/{contractId}/delete", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await admin.PostAsync($"/api/v1/contracts/{contractId}/delete", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}
