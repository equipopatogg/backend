using FluentAssertions;
using Pactogg.Api.Infrastructure.Moderation;

namespace UnitTest;

/// <summary>F2-D76: umbrales exactos de la moderación de texto.</summary>
public sealed class TextModerationEdgeTests
{
    [Fact]
    public void NoLabelsAndLowToxicity_IsApproved() =>
        TextModerationPolicy.Evaluate([], 0.1f).Approved.Should().BeTrue();

    [Fact]
    public void HighToxicityWithoutAnyOtherSignal_IsApproved() =>
        TextModerationPolicy.Evaluate([("VIOLENCE_OR_THREAT", 0.99f)], 0.99f).Approved.Should().BeTrue();

    [Theory]
    [InlineData(0.7f, false)]
    [InlineData(0.69f, true)]
    public void LabelThreshold_IsInclusive(float score, bool approved) =>
        TextModerationPolicy.Evaluate([("INSULT", score)], 0.1f).Approved.Should().Be(approved);

    [Fact]
    public void GameViolence_IsMatchedCaseInsensitively() =>
        TextModerationPolicy.Evaluate([("violence_or_threat", 0.95f)], 0.2f).Approved.Should().BeTrue();

    [Fact]
    public void RepeatedLabels_AreReportedOnce()
    {
        var result = TextModerationPolicy.Evaluate([("INSULT", 0.8f), ("insult", 0.9f)], 0.1f);

        result.Approved.Should().BeFalse();
        result.Labels.Should().ContainSingle();
    }

    [Fact]
    public void BlankLabelNames_AreIgnored() =>
        TextModerationPolicy.Evaluate([("", 0.99f), ("  ", 0.99f)], 0.1f).Approved.Should().BeTrue();

    [Fact]
    public void ToxicityAtThresholdWithMediumSignal_IsRejectedAsToxicity()
    {
        var result = TextModerationPolicy.Evaluate([("INSULT", 0.5f)], TextModerationPolicy.ToxicityThreshold);

        result.Approved.Should().BeFalse();
        result.Labels.Should().Equal("TOXICITY");
    }
}
