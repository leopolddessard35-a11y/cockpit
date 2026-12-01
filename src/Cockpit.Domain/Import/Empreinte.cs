using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Cockpit.Domain.Import;

/// <summary>
/// Empreinte de déduplication (CDC §3) : un mail déjà importé est reconnu par son identifiant de message,
/// sinon par l'empreinte de son contenu, et n'est jamais créé deux fois.
/// </summary>
public static class Empreinte
{
    public static string NormaliserMessageId(string messageId) =>
        messageId.Trim().Trim('<', '>').Trim().ToLowerInvariant();

    public static string DepuisMessageId(string messageId) => "mid:" + NormaliserMessageId(messageId);

    public static string DepuisOctets(ReadOnlySpan<byte> octets) =>
        "sha256:" + Convert.ToHexStringLower(SHA256.HashData(octets));

    /// <summary>
    /// Empreinte d'un contenu sans identifiant : expéditeur, date à la seconde (UTC), objet et corps normalisés.
    /// Les fins de ligne et les espaces de fin de ligne n'y changent rien.
    /// </summary>
    public static string DepuisContenu(string expediteur, DateTimeOffset date, string objet, string corps)
    {
        var lignes = (corps ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n')
            .Split('\n').Select(l => l.TrimEnd());
        var canonique = string.Join('\u001f',
            expediteur.Trim().ToLowerInvariant(),
            date.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            (objet ?? "").Trim(),
            string.Join('\n', lignes).Trim());
        return DepuisOctets(Encoding.UTF8.GetBytes(canonique));
    }

    /// <summary>Empreinte retenue pour un contenu importé.</summary>
    public static string Calculer(ContenuImporte contenu)
    {
        ArgumentNullException.ThrowIfNull(contenu);
        if (!string.IsNullOrWhiteSpace(contenu.MessageId))
        {
            return DepuisMessageId(contenu.MessageId);
        }

        if (!string.IsNullOrWhiteSpace(contenu.EmpreinteFichier))
        {
            return contenu.EmpreinteFichier;
        }

        return DepuisContenu(contenu.De?.Email ?? "", contenu.Date ?? DateTimeOffset.UnixEpoch, contenu.Objet, contenu.Corps);
    }
}
