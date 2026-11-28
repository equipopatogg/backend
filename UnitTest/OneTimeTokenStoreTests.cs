using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using Pactogg.Api.Infrastructure.Options;
using Pactogg.Api.Infrastructure.Redis;
using Pactogg.Api.Infrastructure.Security;

namespace UnitTest;

/// <summary>AUTH-05/06: tokens de un solo uso para verificar correo y restablecer contraseña.</summary>
public sealed class OneTimeTokenStoreTests
{
    private static OneTimeTokenStore Store() =>
        new(new RedisCacheService(new RedisConnection(Options.Create(new RedisOptions()), NullLogger<RedisConnection>.Instance)));

    [Fact]
    public async Task IssuedToken_IsConsumedOnceForItsUser()
    {
        var store = Store();
        var user = ObjectId.GenerateNewId();

        var token = await store.IssueAsync("verify", user, TimeSpan.FromMinutes(10), CancellationToken.None);

        (await store.ConsumeAsync("verify", token, CancellationToken.None)).Should().Be(user);
        (await store.ConsumeAsync("verify", token, CancellationToken.None)).Should().BeNull("un token no se puede usar dos veces");
    }

    [Fact]
    public async Task Token_OnlyWorksForItsPurpose()
    {
        var store = Store();

        var token = await store.IssueAsync("verify", ObjectId.GenerateNewId(), TimeSpan.FromMinutes(10), CancellationToken.None);

        (await store.ConsumeAsync("reset", token, CancellationToken.None)).Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("token-inventado")]
    public async Task UnknownOrBlankToken_IsRejected(string token) =>
        (await Store().ConsumeAsync("verify", token, CancellationToken.None)).Should().BeNull();

    [Fact]
    public async Task OversizedToken_IsRejectedWithoutLookup() =>
        (await Store().ConsumeAsync("verify", new string('a', 129), CancellationToken.None)).Should().BeNull();

    [Fact]
    public async Task IssuedTokens_AreRandomAndUrlSafe()
    {
        var store = Store();
        var user = ObjectId.GenerateNewId();

        var tokens = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            tokens.Add(await store.IssueAsync("reset", user, TimeSpan.FromMinutes(5), CancellationToken.None));
        }

        tokens.Should().OnlyHaveUniqueItems();
        tokens.Should().OnlyContain(token => token.Length == 43 && !token.Contains('+') && !token.Contains('/'));
    }
}
