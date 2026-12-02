using FluentAssertions;
using Pactogg.Api.Modules.Contracts.Lifecycle;

namespace UnitTest;

/// <summary>VOT-04: casos límite de consenso, quórum y cierre anticipado.</summary>
public sealed class VotingRulesEdgeTests
{
    [Fact]
    public void NoJurors_WhileVoting_StaysPending() =>
        VotingRules.Decide(0, 0, 0, 0.66, final: false).Should().Be(VotingDecision.Pending);

    [Theory]
    [InlineData(1.5, 100)]
    [InlineData(0.75, 75)]
    [InlineData(0.0, 50)]
    [InlineData(-1.0, 50)]
    public void ConsensusPercent_OutOfRangeValuesAreClamped(double consensus, int expected) =>
        VotingRules.ConsensusPercent(consensus).Should().Be(expected);

    [Theory]
    [InlineData(3, 0, 3)]
    [InlineData(0, 3, 3)]
    [InlineData(2, 1, 3)]
    [InlineData(1, 2, 3)]
    [InlineData(2, 2, 4)]
    public void WhenEveryJurorVoted_WhileVotingMatchesFinalDecision(int legit, int cheat, int jurors) =>
        VotingRules.Decide(legit, cheat, jurors, 0.66, final: false)
            .Should().Be(VotingRules.Decide(legit, cheat, jurors, 0.66, final: true));

    [Fact]
    public void Unanimity_RequiresAllVotesToCloseEarly()
    {
        VotingRules.Decide(2, 0, 3, 1.0, final: false).Should().Be(VotingDecision.Pending);
        VotingRules.Decide(3, 0, 3, 1.0, final: true).Should().Be(VotingDecision.Fulfilled);
    }

    [Fact]
    public void ExactlyHalfOfTheJurors_IsQuorum() =>
        VotingRules.Decide(1, 0, 2, 0.66, final: true).Should().Be(VotingDecision.Fulfilled);

    [Fact]
    public void MinoritySide_CanNeverWin()
    {
        foreach (var consensus in new[] { 0.5, 0.66, 0.8, 1.0 })
        {
            for (var jurors = 1; jurors <= 7; jurors++)
            {
                for (var legit = 0; legit <= jurors; legit++)
                {
                    var cheat = jurors - legit;
                    var decision = VotingRules.Decide(legit, cheat, jurors, consensus, final: true);
                    if (legit > cheat)
                    {
                        decision.Should().NotBe(VotingDecision.Cheating);
                    }

                    if (cheat > legit)
                    {
                        decision.Should().NotBe(VotingDecision.Fulfilled);
                    }
                }
            }
        }
    }
}
