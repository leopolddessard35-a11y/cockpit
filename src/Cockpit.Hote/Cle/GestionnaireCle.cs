using System.Security.Cryptography;

namespace Cockpit.Hote.Cle;

/// <summary>
/// Protège un secret pour le compte Windows courant (DPAPI dans l'application). Le moteur ne connaît que cette
/// interface : il n'a pas besoin de Windows pour être testé.
/// </summary>
public interface IProtecteurSecret
{
    byte[] Proteger(byte[] secret);

    /// <exception cref="CryptographicException">Le secret n'a pas été protégé pour ce compte.</exception>
    byte[] Deproteger(byte[] secretProtege);
}

/// <summary>La clé de la base n'a pas pu être relue. Le message dit quoi faire (CDC §10).</summary>
public sealed class CleIllisibleException(string message, Exception? cause = null) : Exception(message, cause);

/// <summary>
/// Clé AES-256 de la base : tirée au hasard au premier lancement, jamais écrite en clair, relue à chaque lancement
/// grâce au compte Windows. Sans cette clé, la base et le coffre sont illisibles : c'est voulu (CDC §9).
/// </summary>
public sealed class GestionnaireCle(string dossier, IProtecteurSecret protecteur)
{
    public const string NomFichier = "cle.bin";

    public string Chemin => Path.Combine(dossier, NomFichier);

    public bool Existe => File.Exists(Chemin);

    /// <summary>Lit la clé, ou en crée une au premier lancement.</summary>
    public byte[] ObtenirOuCreer()
    {
        Directory.CreateDirectory(dossier);
        if (!Existe)
        {
            var neuve = RandomNumberGenerator.GetBytes(32);
            // Écriture dans un fichier temporaire puis renommage : une coupure ne laisse jamais une clé tronquée.
            var temporaire = Chemin + ".tmp";
            File.WriteAllBytes(temporaire, protecteur.Proteger(neuve));
            File.Move(temporaire, Chemin, overwrite: true);
            return neuve;
        }

        try
        {
            var cle = protecteur.Deproteger(File.ReadAllBytes(Chemin));
            return cle.Length == 32
                ? cle
                : throw new CleIllisibleException(MessageIllisible);
        }
        catch (CryptographicException e)
        {
            throw new CleIllisibleException(MessageIllisible, e);
        }
    }

    private const string MessageIllisible =
        "La clé de chiffrement n'a pas pu être ouverte : elle n'est lisible que par le compte Windows qui l'a créée. " +
        "Se reconnecter avec ce compte, ou restaurer une sauvegarde faite avec cette clé. Les données n'ont pas été modifiées.";
}
