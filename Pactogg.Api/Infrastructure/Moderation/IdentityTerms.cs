using System.Text.RegularExpressions;

namespace Pactogg.Api.Infrastructure.Moderation;

/// <summary>
/// Palabras de identidad (gay, homosexual, lesbiana, trans...) no son groserías. Comprehend solo evalúa inglés y
/// las marca como odio o insulto aunque se usen de forma neutral, así que se cambian por "persona" antes de mandarlo.
/// Si el texto insulta ("los gays son basura"), el resto de la frase sigue marcando insulto. Los insultos en español
/// ("joto", "maricón") siguen en Moderation:BlockedTerms y se rechazan antes.
/// </summary>
public static partial class IdentityTerms
{
    public static string Neutralize(string text) =>
        string.IsNullOrEmpty(text) ? text : Pattern().Replace(text, "persona");

    [GeneratedRegex(
        @"(?<![\p{L}\p{N}])(gays?|gai|homosexual(es)?|lesbianas?|lesbians?|bisexual(es)?|heterosexual(es)?|heteros?|" +
        @"trans|transg[ée]nero(s)?|transexual(es)?|queer|lgbt[a-z+]*)(?![\p{L}\p{N}])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Pattern();
}
