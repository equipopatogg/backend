using FluentAssertions;
using Pactogg.Api.Common;
using Pactogg.Api.Modules.Evidence;

namespace UnitTest;

/// <summary>EVI-02: casos límite del enlace de evidencia (SSRF, esquemas y dominios parecidos).</summary>
public sealed class EvidenceUrlEdgeTests
{
    private static readonly string[] AllowedHosts = ["youtube.com", "youtu.be", "clips.twitch.tv"];

    [Theory]
    [InlineData("https://YOUTUBE.COM/watch?v=1")]
    [InlineData("https://youtube.com./watch?v=1")]
    [InlineData("https://youtube.com:443/watch?v=1")]
    public void HostCaseTrailingDotAndDefaultPort_AreAccepted(string url) =>
        EvidenceUrlValidator.Validate(url, AllowedHosts).Host.Should().BeEquivalentTo(new Uri(url).Host);

    [Theory]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://127.0.0.1/admin")]
    [InlineData("https://localhost/")]
    [InlineData("https://10.0.0.5/")]
    public void InternalAddresses_AreRejected(string url) => Rejected(url);

    [Theory]
    [InlineData("ftp://youtube.com/video")]
    [InlineData("file:///etc/passwd")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("/watch?v=1")]
    [InlineData("")]
    public void NonHttpsOrRelative_AreRejected(string url) => Rejected(url);

    [Theory]
    [InlineData("https://evil.youtube.com/watch?v=1")]
    [InlineData("https://youtube.co/watch?v=1")]
    [InlineData("https://xyoutube.com/watch?v=1")]
    [InlineData("https://twitch.tv/clip")]
    public void LookalikeOrUnlistedSubdomains_AreRejected(string url) => Rejected(url);

    [Fact]
    public void EmptyAllowList_RejectsEverything() =>
        FluentActions.Invoking(() => EvidenceUrlValidator.Validate("https://youtube.com/watch?v=1", []))
            .Should().Throw<ApiException>().Which.Code.Should().Be(ErrorCodes.InvalidEvidenceUrl);

    private static void Rejected(string url) =>
        FluentActions.Invoking(() => EvidenceUrlValidator.Validate(url, AllowedHosts))
            .Should().Throw<ApiException>().Which.Code.Should().Be(ErrorCodes.InvalidEvidenceUrl);
}
