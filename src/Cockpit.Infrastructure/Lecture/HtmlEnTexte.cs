using System.Net;
using System.Text.RegularExpressions;

namespace Cockpit.Infrastructure.Lecture;

/// <summary>Conversion simple d'un corps HTML en texte lisible, pour l'analyse et la recherche.</summary>
internal static partial class HtmlEnTexte
{
    [GeneratedRegex(@"<(script|style|head)\b[^>]*>.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex BlocsMasques();

    [GeneratedRegex(@"<\s*(br|/p|/div|/li|/tr|/h\d)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Sauts();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Balises();

    [GeneratedRegex(@"[ \t ]+")]
    private static partial Regex Espaces();

    [GeneratedRegex(@"\n\s*\n\s*\n+")]
    private static partial Regex LignesVides();

    public static string Convertir(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return "";
        }

        var t = BlocsMasques().Replace(html, "");
        t = Sauts().Replace(t, "\n");
        t = Balises().Replace(t, "");
        t = WebUtility.HtmlDecode(t);
        t = Espaces().Replace(t, " ");
        t = string.Join('\n', t.Split('\n').Select(l => l.Trim()));
        return LignesVides().Replace(t, "\n\n").Trim();
    }
}
