using System.Text.RegularExpressions;

namespace Cockpit.Domain.Import;

/// <summary>
/// Domaines de messagerie des clients (décision A57) : ce qui s'apprend d'une adresse, et ce qui ne doit jamais être appris
/// (messageries publiques, domaine de l'utilisateur).
/// </summary>
public static partial class DomainesClients
{
    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@(?<d>[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,})", RegexOptions.CultureInvariant)]
    private static partial Regex Adresse();

    /// <summary>Messageries publiques : un domaine partagé par des milliers d'inconnus ne désigne aucun client.</summary>
    public static readonly IReadOnlySet<string> Publics = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "gmail.com", "googlemail.com", "outlook.com", "outlook.fr", "hotmail.com", "hotmail.fr", "live.com", "live.fr", "msn.com",
        "yahoo.com", "yahoo.fr", "orange.fr", "wanadoo.fr", "free.fr", "sfr.fr", "laposte.net", "icloud.com", "me.com",
        "protonmail.com", "proton.me", "gmx.com", "bluewin.ch", "sunrise.ch", "hispeed.ch", "aol.com",
        "atlassian.net", "atlassian.com", "jira.com",   // outils partagés : jamais le domaine d'un client
    };

    /// <summary>Domaines (en minuscules) des adresses citées dans un texte, sans doublon.</summary>
    public static IReadOnlyList<string> Extraire(string? texte) =>
        string.IsNullOrWhiteSpace(texte)
            ? []
            : Adresse().Matches(texte).Select(m => m.Groups["d"].Value.ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>Vrai si le domaine peut désigner un client : ni public, ni celui de l'utilisateur.</summary>
    public static bool EstApprenable(string domaine, IEnumerable<string> domainesInternes) =>
        !string.IsNullOrWhiteSpace(domaine) && !Publics.Contains(domaine)
        && !domainesInternes.Contains(domaine, StringComparer.OrdinalIgnoreCase);
}
