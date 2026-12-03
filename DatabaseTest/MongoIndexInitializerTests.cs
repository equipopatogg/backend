using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Pactogg.Api.Infrastructure.Mongo;
using Pactogg.Api.Infrastructure.Options;
using Testcontainers.MongoDb;

namespace DatabaseTest;

public sealed class MongoIndexInitializerTests
{
    [DockerFact]
    public async Task Initializer_CreatesUniqueEmailIndex()
    {
        var container = new MongoDbBuilder("mongo:7.0").Build();

        try
        {
            await container.StartAsync();

            var context = new MongoContext(Options.Create(new MongoOptions
            {
                ConnectionString = container.GetConnectionString(),
                DatabaseName = "pactogg_test"
            }));
            var initializer = new MongoIndexInitializer(context, NullLogger<MongoIndexInitializer>.Instance);

            await initializer.StartAsync(CancellationToken.None);
            try
            {
                var names = new List<string>();
                var deadline = DateTime.UtcNow.AddSeconds(30);
                while (DateTime.UtcNow < deadline)
                {
                    var indexes = await context.Users.Indexes.List().ToListAsync();
                    names = indexes.Select(index => index["name"].AsString).ToList();
                    if (names.Contains("ux_users_email"))
                    {
                        break;
                    }

                    await Task.Delay(250);
                }

                names.Should().Contain("ux_users_email");
            }
            finally
            {
                await initializer.StopAsync(CancellationToken.None);
            }
        }
        finally
        {
            await container.DisposeAsync();
        }
    }
}

public sealed class PointsLedgerIndexTests
{
    /// <summary>
    /// TOR-06/TOR-07: el índice único del historial solo aplica a contratos. El índice viejo (que también abarcaba
    /// torneos) se borra al arrancar y la misma persona puede tener varios movimientos tournament_entry del mismo torneo.
    /// </summary>
    [DockerFact]
    public async Task Initializer_ReplacesLegacyIndex_AndAllowsRepeatedTournamentEntries()
    {
        var container = new MongoDbBuilder("mongo:7.0").Build();

        try
        {
            await container.StartAsync();
            var context = new MongoContext(Options.Create(new MongoOptions
            {
                ConnectionString = container.GetConnectionString(),
                DatabaseName = "pactogg_test"
            }));
            var keys = Builders<Pactogg.Api.Modules.Points.Domain.PointsLedgerEntry>.IndexKeys.Ascending(x => x.RefId).Ascending(x => x.Type).Ascending(x => x.UserId);
            await context.PointsLedger.Indexes.CreateOneAsync(new CreateIndexModel<Pactogg.Api.Modules.Points.Domain.PointsLedgerEntry>(
                keys,
                new CreateIndexOptions { Unique = true, Name = "ux_points_ledger_ref_type_user" }));

            var initializer = new MongoIndexInitializer(context, NullLogger<MongoIndexInitializer>.Instance);
            await initializer.StartAsync(CancellationToken.None);
            try
            {
                var names = new List<string>();
                var deadline = DateTime.UtcNow.AddSeconds(30);
                while (DateTime.UtcNow < deadline)
                {
                    names = (await context.PointsLedger.Indexes.List().ToListAsync()).Select(x => x["name"].AsString).ToList();
                    if (names.Contains("ux_points_ledger_contract_ref_type_user"))
                    {
                        break;
                    }

                    await Task.Delay(250);
                }

                names.Should().Contain("ux_points_ledger_contract_ref_type_user").And.NotContain("ux_points_ledger_ref_type_user");

                var tournament = MongoDB.Bson.ObjectId.GenerateNewId();
                var user = MongoDB.Bson.ObjectId.GenerateNewId();
                Pactogg.Api.Modules.Points.Domain.PointsLedgerEntry Entry(string refType, int amount) => new()
                {
                    Id = MongoDB.Bson.ObjectId.GenerateNewId(),
                    GroupId = MongoDB.Bson.ObjectId.GenerateNewId(),
                    UserId = user,
                    Type = "tournament_entry",
                    Amount = amount,
                    RefType = refType,
                    RefId = tournament,
                    CreatedAt = DateTime.UtcNow
                };

                await context.PointsLedger.InsertOneAsync(Entry("tournament", -30));
                await context.PointsLedger.InsertOneAsync(Entry("tournament", -30));
                await context.PointsLedger.InsertOneAsync(Entry("tournament", 30));
                await context.PointsLedger.InsertOneAsync(Entry("contract", -10));
                var duplicate = () => context.PointsLedger.InsertOneAsync(Entry("contract", -10));
                await duplicate.Should().ThrowAsync<MongoWriteException>("en contratos sigue habiendo un solo movimiento por tipo y persona");
            }
            finally
            {
                await initializer.StopAsync(CancellationToken.None);
            }
        }
        finally
        {
            await container.DisposeAsync();
        }
    }
}

public sealed class DockerFactAttribute : FactAttribute
{
    public DockerFactAttribute()
    {
        if (!File.Exists("/var/run/docker.sock") && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOCKER_HOST")))
        {
            Skip = "Docker no está disponible.";
        }
    }
}
