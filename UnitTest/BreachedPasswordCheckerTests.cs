using System.Net;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Pactogg.Api.Infrastructure.Security;

namespace UnitTest;

/// <summary>C05 / ASVS 2.1.7: contraseñas filtradas o triviales.</summary>
public sealed class BreachedPasswordCheckerTests
{
    [Theory]
    [InlineData("password1234")]
    [InlineData("PASSWORD1234")]
    [InlineData("123456789012")]
    [InlineData("qwertyuiopas")]
    [InlineData("contraseña123")]
    [InlineData("pactogg12345")]
    public void CommonPasswords_AreRejected(string password) =>
        CommonPasswordList.IsCommon(password).Should().BeTrue();

    [Theory]
    [InlineData("aaaaaaaaaaaa")]
    [InlineData("abababababab")]
    [InlineData("abcdefghijklmn")]
    [InlineData("mnopqrstuvwx")]
    [InlineData("zyxwvutsrqpo")]
    public void TrivialPatterns_AreRejected(string password) =>
        CommonPasswordList.IsCommon(password).Should().BeTrue();

    [Theory]
    [InlineData("frase larga de ejemplo")]
    [InlineData("mi gato juega fortnite los martes")]
    [InlineData("Torneo-De-Rocket-League-2026")]
    public void LongPassphrases_AreAccepted(string password) =>
        CommonPasswordList.IsCommon(password).Should().BeFalse();

    [Fact]
    public void PasswordWithTheNickname_IsRejected() =>
        CommonPasswordList.ContainsPersonalWord("SoyElGamerPro2026!", ["gamerpro"]).Should().BeTrue();

    [Fact]
    public void PasswordWithTheEmailLocalPart_IsRejected() =>
        CommonPasswordList.ContainsPersonalWord("davidmontoya-segura", ["DavidMontoya"]).Should().BeTrue();

    [Fact]
    public void ShortOrEmptyPersonalWords_AreIgnored() =>
        CommonPasswordList.ContainsPersonalWord("frase larga de ejemplo", ["de", null, "", "  "]).Should().BeFalse();

    [Fact]
    public void RangeResponse_MatchesTheSuffixCaseInsensitively() =>
        PwnedPasswordsClient.ContainsSuffix("0018A45C4D1DEF81644B54AB7F969B88D65:3\r\nABCDEF0123456789ABCDEF0123456789ABC:12\r\n", "abcdef0123456789abcdef0123456789abc")
            .Should().BeTrue();

    [Fact]
    public void RangeResponse_IgnoresPaddingWithZeroCount() =>
        PwnedPasswordsClient.ContainsSuffix("ABCDEF0123456789ABCDEF0123456789ABC:0\n", "ABCDEF0123456789ABCDEF0123456789ABC")
            .Should().BeFalse();

    [Fact]
    public void RangeResponse_WithoutTheSuffix_IsNotAMatch() =>
        PwnedPasswordsClient.ContainsSuffix("1111111111111111111111111111111111A:5\nmalformada\n:7\n", "ABCDEF0123456789ABCDEF0123456789ABC")
            .Should().BeFalse();

    [Fact]
    public async Task OnlyThePrefix_LeavesTheServer()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, string.Empty);
        var client = new PwnedPasswordsClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.pwnedpasswords.com/") }, NullLogger<PwnedPasswordsClient>.Instance);

        await client.IsPwnedAsync("frase larga de ejemplo", CancellationToken.None);

        var path = handler.LastRequest!.RequestUri!.AbsolutePath;
        path.Should().MatchRegex("^/range/[0-9A-F]{5}$");
        handler.LastRequest.Headers.GetValues("Add-Padding").Should().Equal("true");
        handler.LastRequest.RequestUri.ToString().Should().NotContain("frase");
    }

    [Fact]
    public async Task KnownBreachedPassword_IsDetected()
    {
        // SHA-1("password1234") = E6B6AFBD6D76BB5D2041542D7D2E3FAC5BB05593
        var handler = new RecordingHandler(HttpStatusCode.OK, "FBD6D76BB5D2041542D7D2E3FAC5BB05593:250000\n");
        var client = new PwnedPasswordsClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.pwnedpasswords.com/") }, NullLogger<PwnedPasswordsClient>.Instance);

        (await client.IsPwnedAsync("password1234", CancellationToken.None)).Should().BeTrue();
        handler.LastRequest!.RequestUri!.AbsolutePath.Should().Be("/range/E6B6A");
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task ServiceErrors_FailOpen(HttpStatusCode status)
    {
        var client = new PwnedPasswordsClient(new HttpClient(new RecordingHandler(status, string.Empty)) { BaseAddress = new Uri("https://x.test/") }, NullLogger<PwnedPasswordsClient>.Instance);
        (await client.IsPwnedAsync("frase larga de ejemplo", CancellationToken.None)).Should().BeFalse();
    }

    [Fact]
    public async Task NetworkFailure_FailsOpen()
    {
        var client = new PwnedPasswordsClient(new HttpClient(new ThrowingHandler()) { BaseAddress = new Uri("https://x.test/") }, NullLogger<PwnedPasswordsClient>.Instance);
        (await client.IsPwnedAsync("frase larga de ejemplo", CancellationToken.None)).Should().BeFalse();
    }

    [Fact]
    public async Task Checker_WithPwnedDisabled_UsesOnlyTheLocalList()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var checker = new BreachedPasswordChecker(Options.Create(new PasswordPolicyOptions { CheckPwnedPasswords = false }), services);

        (await checker.IsCompromisedAsync("password1234", [], CancellationToken.None)).Should().BeTrue();
        (await checker.IsCompromisedAsync("frase larga de ejemplo", [], CancellationToken.None)).Should().BeFalse();
        (await checker.IsCompromisedAsync("el gamerpro gana siempre", ["gamerpro"], CancellationToken.None)).Should().BeTrue();
    }

    [Fact]
    public void Defaults_CheckPwnedPasswordsWithAShortTimeout()
    {
        var options = new PasswordPolicyOptions();
        options.CheckPwnedPasswords.Should().BeTrue();
        options.PwnedPasswordsTimeoutMs.Should().BeInRange(500, 5000);
    }

    private sealed class RecordingHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("sin red");
    }
}
