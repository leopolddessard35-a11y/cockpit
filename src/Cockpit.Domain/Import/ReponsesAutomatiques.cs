using System.Text.RegularExpressions;

namespace Cockpit.Domain.Import;

/// <summary>
/// Détection des réponses automatiques d'absence, qui ne doivent pas clore une attente client (CDC §7).
/// </summary>
public static partial class ReponsesAutomatiques
{
    [GeneratedRegex(@"^\s*(réponse automatique|reponse automatique|absence|absent|automatic reply|auto-reply|autoreply|out of office|abwesenheitsnotiz)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ObjetAutomatique();

    /// <param name="objet">Objet du mail.</param>
    /// <param name="enTete">Lecture d'un en-tête par son nom (insensible à la casse), <c>null</c> s'il est absent.</param>
    public static bool Detecter(string? objet, Func<string, string?> enTete)
    {
        ArgumentNullException.ThrowIfNull(enTete);
        var autoSubmitted = enTete("Auto-Submitted");
        if (!string.IsNullOrWhiteSpace(autoSubmitted) && !autoSubmitted.Trim().Equals("no", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(enTete("X-Autoreply")) || !string.IsNullOrWhiteSpace(enTete("X-Autorespond")))
        {
            return true;
        }

        return ObjetAutomatique().IsMatch(Objet.Nettoyer(objet));
    }
}
