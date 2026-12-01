using System.Security.Cryptography;
using System.Text;
using Cockpit.Application.Ports;
using Cockpit.Domain.Import;

namespace Cockpit.Infrastructure.Stockage;

/// <summary>
/// Coffre des originaux et des pièces jointes (CDC §8, §9) : chaque contenu est stocké une seule fois,
/// sous son empreinte SHA-256, chiffré en AES-256-GCM avec une clé dérivée de la clé de la base.
/// Format d'un fichier : nonce (12 octets) | texte chiffré | étiquette d'authentification (16 octets).
/// </summary>
public sealed class CoffreFichiers : ICoffreFichiers
{
    private const int TailleNonce = 12;
    private const int TailleEtiquette = 16;
    private readonly string _dossier;
    private readonly byte[] _cle;

    public CoffreFichiers(string dossier, byte[] cleBase)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dossier);
        ArgumentNullException.ThrowIfNull(cleBase);
        if (cleBase.Length != 32)
        {
            throw new ArgumentException("La clé de chiffrement doit faire 256 bits (32 octets).", nameof(cleBase));
        }

        _dossier = dossier;
        _cle = HKDF.DeriveKey(HashAlgorithmName.SHA256, cleBase, 32, info: Encoding.UTF8.GetBytes("cockpit/coffre/v1"));
        Directory.CreateDirectory(_dossier);
    }

    public string Dossier => _dossier;

    public string Deposer(byte[] contenu)
    {
        ArgumentNullException.ThrowIfNull(contenu);
        var empreinte = Empreinte.DepuisOctets(contenu);
        var chemin = Chemin(empreinte);
        if (File.Exists(chemin))
        {
            return empreinte;
        }

        var nonce = RandomNumberGenerator.GetBytes(TailleNonce);
        var chiffre = new byte[contenu.Length];
        var etiquette = new byte[TailleEtiquette];
        using (var aes = new AesGcm(_cle, TailleEtiquette))
        {
            aes.Encrypt(nonce, contenu, chiffre, etiquette, Encoding.UTF8.GetBytes(empreinte));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        var temporaire = chemin + ".tmp";
        using (var flux = File.Create(temporaire))
        {
            flux.Write(nonce);
            flux.Write(chiffre);
            flux.Write(etiquette);
        }

        File.Move(temporaire, chemin, overwrite: true);
        return empreinte;
    }

    public byte[] Lire(string empreinte)
    {
        var chemin = Chemin(empreinte);
        if (!File.Exists(chemin))
        {
            throw new FileNotFoundException(
                "Ce fichier d'origine est introuvable dans le coffre de Cockpit. Restaurer la dernière sauvegarde, ou réimporter le fichier.", chemin);
        }

        var octets = File.ReadAllBytes(chemin);
        if (octets.Length < TailleNonce + TailleEtiquette)
        {
            throw Endommage();
        }

        var chiffre = octets.AsSpan(TailleNonce, octets.Length - TailleNonce - TailleEtiquette);
        var clair = new byte[chiffre.Length];
        try
        {
            using var aes = new AesGcm(_cle, TailleEtiquette);
            aes.Decrypt(octets.AsSpan(0, TailleNonce), chiffre, octets.AsSpan(octets.Length - TailleEtiquette), clair, Encoding.UTF8.GetBytes(empreinte));
        }
        catch (AuthenticationTagMismatchException ex)
        {
            throw Endommage(ex);
        }

        return clair;
    }

    public bool Contient(string empreinte) => File.Exists(Chemin(empreinte));

    /// <summary>Empreintes présentes dans le coffre (sauvegarde incrémentale).</summary>
    public IEnumerable<string> Lister() =>
        Directory.EnumerateFiles(_dossier, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(".tmp", StringComparison.Ordinal))
            .Select(f => "sha256:" + Path.GetFileName(f));

    private string Chemin(string empreinte)
    {
        const string prefixe = "sha256:";
        if (!empreinte.StartsWith(prefixe, StringComparison.Ordinal) || empreinte.Length != prefixe.Length + 64
            || !empreinte[prefixe.Length..].All(Uri.IsHexDigit))
        {
            throw new ArgumentException($"Empreinte invalide : « {empreinte} ».", nameof(empreinte));
        }

        var hex = empreinte[prefixe.Length..];
        return Path.Combine(_dossier, hex[..2], hex);
    }

    private static InvalidDataException Endommage(Exception? cause = null) =>
        new("Ce fichier du coffre est endommagé ou a été modifié hors de Cockpit. Restaurer la dernière sauvegarde.", cause);
}
