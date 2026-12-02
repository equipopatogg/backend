using System.Text.Json;
using FluentAssertions;
using Pactogg.Api.Infrastructure.Options;
using Pactogg.Api.Infrastructure.Security;

namespace UnitTest;

/// <summary>C33, C05 y C23: la configuración que viaja en la imagen es la segura; desarrollo y pruebas la relajan aparte.</summary>
public sealed class SecureDefaultsTests
{
    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Pactogg.sln")))
        {
            dir = dir.Parent;
        }

        dir.Should().NotBeNull("las pruebas corren dentro del repositorio");
        return Path.Combine([dir!.FullName, .. parts]);
    }

    private static JsonElement Settings(string file) =>
        JsonDocument.Parse(File.ReadAllText(RepoFile("Pactogg.Api", file))).RootElement;

    [Fact]
    public void ProductionSettings_RequireVerifiedEmail() =>
        Settings("appsettings.json").GetProperty("Auth").GetProperty("RequireVerifiedEmail").GetBoolean().Should().BeTrue();

    [Fact]
    public void ProductionSettings_CheckPwnedPasswords() =>
        Settings("appsettings.json").GetProperty("PasswordPolicy").GetProperty("CheckPwnedPasswords").GetBoolean().Should().BeTrue();

    [Fact]
    public void DevelopmentSettings_RelaxOnlyForLocalWork()
    {
        var dev = Settings("appsettings.Development.json");
        dev.GetProperty("Auth").GetProperty("RequireVerifiedEmail").GetBoolean().Should().BeFalse();
        dev.GetProperty("PasswordPolicy").GetProperty("CheckPwnedPasswords").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public void OptionDefaults_AreTheSecureOnes()
    {
        new AuthOptions().RequireVerifiedEmail.Should().BeTrue();
        new PasswordPolicyOptions().CheckPwnedPasswords.Should().BeTrue();
    }

    [Fact]
    public void ProductionHost_ForcesVerifiedEmail()
    {
        var program = File.ReadAllText(RepoFile("Pactogg.Api", "Program.cs"));
        program.Should().Contain("options.RequireVerifiedEmail |= builder.Environment.IsProduction()");
    }

    [Theory]
    [InlineData("log_retention_days")]
    [InlineData("log_bucket_retention_days")]
    public void LogRetention_IsTwelveMonths(string variable)
    {
        var tf = File.ReadAllText(RepoFile("deploy", "terraform", "variables.tf"));
        var start = tf.IndexOf($"variable \"{variable}\"", StringComparison.Ordinal);
        start.Should().BeGreaterThan(-1);
        var block = tf[start..tf.IndexOf('}', start)];
        block.Should().MatchRegex(@"default\s*=\s*365");
    }

    [Fact]
    public void Gateway_DoesNotOpenPort80()
    {
        var sg = File.ReadAllText(RepoFile("deploy", "terraform", "security.tf"));
        sg.Should().NotContain("from_port         = 80");
        File.ReadAllText(RepoFile("deploy", "terraform", "user_data.sh.tftpl")).Should().Contain("disable_http_challenge");
    }

    [Fact]
    public void Cdn_HasWafAndAccessLogs()
    {
        var cdn = File.ReadAllText(RepoFile("deploy", "terraform", "cdn.tf"));
        cdn.Should().Contain("web_acl_id").And.Contain("logging_config");
    }
}
