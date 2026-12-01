using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Pactogg.Api.Infrastructure.Security;

/// <summary>ASVS 2.1.7 (C05): rechaza contraseñas que aparecen en filtraciones conocidas o que son triviales.</summary>
public interface IBreachedPasswordChecker
{
    Task<bool> IsCompromisedAsync(string password, IEnumerable<string?> personalWords, CancellationToken cancellationToken);
}

public sealed class PasswordPolicyOptions
{
    public const string SectionName = "PasswordPolicy";

    /// <summary>Consulta Have I Been Pwned por k-anonimato (solo viajan los 5 primeros caracteres del SHA-1).</summary>
    public bool CheckPwnedPasswords { get; set; } = true;

    public int PwnedPasswordsTimeoutMs { get; set; } = 2000;
}

/// <summary>Lista local: contraseñas de 12+ caracteres que encabezan las listas públicas de filtraciones y patrones triviales.</summary>
public static class CommonPasswordList
{
    private static readonly HashSet<string> s_common = new(StringComparer.Ordinal)
    {
        "123456789012", "1234567890123", "12345678901234", "123456789123", "111111111111", "000000000000",
        "123123123123", "qwertyuiopas", "qwertyuiop12", "qwertyuiop123", "qwerty123456", "1q2w3e4r5t6y",
        "1qaz2wsx3edc", "zaq12wsxcde3", "asdfghjkl123", "asdfghjklñ12", "password1234", "password12345",
        "password123456", "passwordpassword", "contraseña123", "contrasena123", "contrasena1234", "contraseña1234",
        "iloveyou1234", "teamo123456", "teamo1234567", "abcdefghijkl", "abc123456789", "abcd12345678",
        "welcome12345", "letmein12345", "administrator", "administrador", "admin1234567", "qwertyqwerty",
        "superman1234", "batman123456", "pokemon12345", "minecraft123", "fortnite1234", "playstation1",
        "playstation4", "playstation5", "xbox12345678", "nintendo1234", "gamer1234567", "callofduty12",
        "leagueoflegends", "counterstrike", "dragonball123", "naruto123456", "barcelona123", "realmadrid123",
        "americadecali", "chivas123456", "mexico123456", "mexico2026mx", "pactogg12345", "pactogg123456",
    };

    public static bool IsCommon(string password)
    {
        var lower = password.ToLowerInvariant();
        if (s_common.Contains(lower) || lower.Distinct().Count() <= 2)
        {
            return true;
        }

        return IsSequential(lower);
    }

    public static bool ContainsPersonalWord(string password, IEnumerable<string?> personalWords)
    {
        var lower = password.ToLowerInvariant();
        return personalWords
            .Where(word => !string.IsNullOrWhiteSpace(word))
            .Select(word => word!.Trim().ToLowerInvariant())
            .Where(word => word.Length >= 4)
            .Any(lower.Contains);
    }

    private static bool IsSequential(string value)
    {
        var ascending = true;
        var descending = true;
        for (var i = 1; i < value.Length; i++)
        {
            ascending &= value[i] == value[i - 1] + 1;
            descending &= value[i] == value[i - 1] - 1;
        }

        return ascending || descending;
    }
}

/// <summary>Cliente del API de rangos de Pwned Passwords. Si no responde a tiempo, deja pasar y lo registra (falla abierta).</summary>
public sealed class PwnedPasswordsClient
{
    private readonly HttpClient _http;
    private readonly ILogger<PwnedPasswordsClient> _logger;

    public PwnedPasswordsClient(HttpClient http, ILogger<PwnedPasswordsClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<bool> IsPwnedAsync(string password, CancellationToken cancellationToken)
    {
        // SHA-1 solo como índice del servicio (k-anonimato), no para guardar contraseñas.
#pragma warning disable CA5350
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));
#pragma warning restore CA5350
        var prefix = hash[..5];
        var suffix = hash[5..];
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"range/{prefix}");
            request.Headers.Add("Add-Padding", "true");
            using var response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Pwned Passwords respondió {StatusCode}; se omite la verificación.", (int)response.StatusCode);
                return false;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            return ContainsSuffix(body, suffix);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Pwned Passwords no respondió; se omite la verificación.");
            return false;
        }
    }

    /// <summary>Cada línea es SUFIJO:CONTEO; el relleno trae conteo 0 y no cuenta como filtración.</summary>
    public static bool ContainsSuffix(string body, string suffix)
    {
        foreach (var line in body.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = line.IndexOf(':');
            if (separator <= 0)
            {
                continue;
            }

            if (line.AsSpan(0, separator).Equals(suffix, StringComparison.OrdinalIgnoreCase)
                && int.TryParse(line.AsSpan(separator + 1), out var count)
                && count > 0)
            {
                return true;
            }
        }

        return false;
    }
}

public sealed class BreachedPasswordChecker : IBreachedPasswordChecker
{
    private readonly PwnedPasswordsClient? _pwned;
    private readonly PasswordPolicyOptions _options;

    public BreachedPasswordChecker(IOptions<PasswordPolicyOptions> options, IServiceProvider services)
    {
        _options = options.Value;
        _pwned = _options.CheckPwnedPasswords ? services.GetService<PwnedPasswordsClient>() : null;
    }

    public async Task<bool> IsCompromisedAsync(string password, IEnumerable<string?> personalWords, CancellationToken cancellationToken)
    {
        if (CommonPasswordList.IsCommon(password) || CommonPasswordList.ContainsPersonalWord(password, personalWords))
        {
            return true;
        }

        return _pwned is not null && await _pwned.IsPwnedAsync(password, cancellationToken);
    }
}
