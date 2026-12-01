using System.Globalization;
using System.Text.RegularExpressions;

namespace Cockpit.Domain.Import;

/// <summary>Message d'une conversation Teams collée ; auteur et heure absents si le format n'est pas reconnu.</summary>
public sealed record MessageColle(string? Auteur, DateTime? Horodatage, string Texte);

/// <summary>
/// Découpe un texte copié depuis Teams en messages (auteur, heure), CDC §14.
/// Deux formats sont reconnus ; le format exact reste à valider sur un vrai fil Teams.
/// </summary>
public static partial class DecoupageTeams
{
    // « [30/11 10:42] Hélène Brun » ou « [10:42] Hélène Brun »
    [GeneratedRegex(@"^\[(?:(\d{1,2})/(\d{1,2})(?:/(\d{2,4}))?\s+)?(\d{1,2}):(\d{2})\]\s+(\p{L}[\p{L}\p{M}' .-]{1,60})$")]
    private static partial Regex EnTeteCrochets();

    // « Marc Teyssier   09:12 »
    [GeneratedRegex(@"^(\p{Lu}[\p{L}\p{M}'.-]*(?:\s\p{L}[\p{L}\p{M}'.-]*){0,4})\s{2,}(\d{1,2}):(\d{2})$")]
    private static partial Regex EnTeteNomHeure();

    public static IReadOnlyList<MessageColle> Decouper(string texte, DateOnly reference)
    {
        var lignes = (texte ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var messages = new List<MessageColle>();
        string? auteur = null;
        DateTime? horodatage = null;
        var corps = new List<string>();
        var enTeteVu = false;

        void Clore()
        {
            var t = string.Join('\n', corps).Trim();
            if (enTeteVu || t.Length > 0)
            {
                messages.Add(new MessageColle(auteur, horodatage, t));
            }

            corps.Clear();
        }

        foreach (var brute in lignes)
        {
            var ligne = brute.TrimEnd();
            if (LireEnTete(ligne.Trim(), reference) is { } entete)
            {
                if (enTeteVu || corps.Count > 0)
                {
                    Clore();
                }

                (auteur, horodatage, enTeteVu) = (entete.Auteur, entete.Horodatage, true);
                continue;
            }

            corps.Add(ligne.Trim());
        }

        Clore();
        return messages.Where(m => m.Texte.Length > 0 || m.Auteur is not null).ToList();
    }

    private static (string Auteur, DateTime Horodatage)? LireEnTete(string ligne, DateOnly reference)
    {
        if (EnTeteCrochets().Match(ligne) is { Success: true } c)
        {
            var jour = c.Groups[1].Success ? Entier(c.Groups[1]) : reference.Day;
            var mois = c.Groups[2].Success ? Entier(c.Groups[2]) : reference.Month;
            var annee = c.Groups[3].Success ? (c.Groups[3].Length == 2 ? 2000 + Entier(c.Groups[3]) : Entier(c.Groups[3])) : reference.Year;
            if (mois is < 1 or > 12 || jour < 1 || jour > DateTime.DaysInMonth(annee, mois))
            {
                return null;
            }

            return (c.Groups[6].Value.Trim(), new DateTime(annee, mois, jour, Entier(c.Groups[4]), Entier(c.Groups[5]), 0));
        }

        if (EnTeteNomHeure().Match(ligne) is { Success: true } n)
        {
            return (n.Groups[1].Value.Trim(), new DateTime(reference.Year, reference.Month, reference.Day, Entier(n.Groups[2]), Entier(n.Groups[3]), 0));
        }

        return null;
    }

    private static int Entier(Group g) => int.Parse(g.Value, CultureInfo.InvariantCulture);
}
