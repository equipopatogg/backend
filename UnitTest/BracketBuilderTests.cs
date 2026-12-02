using FluentAssertions;
using MongoDB.Bson;
using Pactogg.Api.Modules.Tournaments;
using Pactogg.Api.Modules.Tournaments.Domain;

namespace UnitTest;

/// <summary>TOR-07 / 010-R7: bracket de eliminación directa con byes.</summary>
public sealed class BracketBuilderTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    private static List<ObjectId> Groups(int count) =>
        Enumerable.Range(0, count).Select(_ => ObjectId.GenerateNewId()).ToList();

    private static IReadOnlyList<Match> Build(IReadOnlyList<ObjectId> groups, int seed = 7) =>
        BracketBuilder.Build(ObjectId.GenerateNewId(), groups, new Random(seed), Now);

    [Theory]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(4, 4)]
    [InlineData(5, 8)]
    [InlineData(8, 8)]
    [InlineData(9, 16)]
    public void SizeFor_RoundsUpToNextPowerOfTwo(int groups, int expected) =>
        BracketBuilder.SizeFor(groups).Should().Be(expected);

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    [InlineData(-3)]
    public void SizeFor_LessThanTwoGroups_Throws(int groups)
    {
        var action = () => BracketBuilder.SizeFor(groups);

        action.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(3, 3)]
    [InlineData(5, 7)]
    [InlineData(8, 7)]
    public void Build_CreatesSizeMinusOneMatches(int groups, int expected) =>
        Build(Groups(groups)).Should().HaveCount(expected);

    [Fact]
    public void Build_EveryGroupAppearsExactlyOnceInTheFirstRound()
    {
        var groups = Groups(6);

        var firstRound = Build(groups).Where(match => match.Round == 1).ToList();
        var placed = firstRound.Select(match => match.P1GroupId)
            .Concat(firstRound.Select(match => match.P2GroupId))
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .ToList();

        placed.Should().BeEquivalentTo(groups);
        placed.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Build_ByesAdvanceAutomaticallyAndNeverFaceAnotherBye()
    {
        var matches = Build(Groups(5));
        var byes = matches.Where(match => match.Status == "bye").ToList();

        byes.Should().HaveCount(3);
        matches.Where(match => match.Round == 1).Should().OnlyContain(match => match.P1GroupId != null);
        foreach (var bye in byes)
        {
            bye.WinnerGroupId.Should().Be(bye.P1GroupId);
            var next = matches.Single(match => match.Id == bye.NextMatchId);
            var slot = bye.Position % 2 == 0 ? next.P1GroupId : next.P2GroupId;
            slot.Should().Be(bye.WinnerGroupId);
        }
    }

    [Fact]
    public void Build_PowerOfTwoGroups_HasNoByes()
    {
        var matches = Build(Groups(4));

        matches.Should().NotContain(match => match.Status == "bye");
        matches.Where(match => match.Round == 1).Should().OnlyContain(match => match.P1GroupId != null && match.P2GroupId != null);
    }

    [Fact]
    public void Build_LinksEachMatchToTheNextRoundAndOnlyTheFinalHasNoNext()
    {
        var matches = Build(Groups(8));
        var lastRound = matches.Max(match => match.Round);

        matches.Where(match => match.Round == lastRound).Should().ContainSingle().Which.NextMatchId.Should().BeNull();
        foreach (var match in matches.Where(match => match.Round < lastRound))
        {
            var next = matches.Single(candidate => candidate.Id == match.NextMatchId);
            next.Round.Should().Be(match.Round + 1);
            next.Position.Should().Be(match.Position / 2);
        }
    }

    [Fact]
    public void Build_SameSeedProducesSameDrawAndStampsTournament()
    {
        var groups = Groups(7);
        var tournament = ObjectId.GenerateNewId();

        var first = BracketBuilder.Build(tournament, groups, new Random(42), Now);
        var second = BracketBuilder.Build(tournament, groups, new Random(42), Now);

        first.Where(match => match.Round == 1).Select(match => match.P1GroupId)
            .Should().Equal(second.Where(match => match.Round == 1).Select(match => match.P1GroupId));
        first.Should().OnlyContain(match => match.TournamentId == tournament && match.UpdatedAt == Now);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void PlaceWinner_EvenPositionGoesToP1AndOddToP2(int position, bool expectP1)
    {
        var winner = ObjectId.GenerateNewId();
        var next = new Match();

        BracketBuilder.PlaceWinner(next, new Match { Position = position, WinnerGroupId = winner });

        (expectP1 ? next.P1GroupId : next.P2GroupId).Should().Be(winner);
        (expectP1 ? next.P2GroupId : next.P1GroupId).Should().BeNull();
    }
}
