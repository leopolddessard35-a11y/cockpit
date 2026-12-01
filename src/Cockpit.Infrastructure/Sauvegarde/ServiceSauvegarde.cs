using System.Globalization;
using System.Text.Json;
using Cockpit.Application.Ports;
using Cockpit.Infrastructure.Stockage;

namespace Cockpit.Infrastructure.Sauvegarde;

/// <summary>Sauvegarde disponible pour la restauration.</summary>
public sealed record InfoSauvegarde(string Chemin, DateTimeOffset Date, long Taille)
{
    /// <summary>« Sauvegarde du 27/11/2026 à 18 h 00 (2,4 Mo) ».</summary>
    public string Libelle =>
        $"Sauvegarde du {Date:dd/MM/yyyy} à {Date:HH} h {Date:mm} ({(Taille / 1024d / 1024d).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',')} Mo)";
}

/// <summary>
/// Sauvegarde quotidienne chiffrée conservée 30 jours, et restauration guidée (CDC §8, §11).
/// <list type="bullet">
/// <item>La base est copiée chiffrée avec la même clé (<c>sqlcipher_export</c>).</item>
/// <item>Les fichiers du coffre, déjà chiffrés et nommés par empreinte, sont copiés une seule fois (incrémental).</item>
/// <item>Avant une restauration, la base actuelle est mise de côté : rien n'est perdu.</item>
/// </list>
/// </summary>
public sealed class ServiceSauvegarde
{
    public static readonly TimeSpan Conservation = TimeSpan.FromDays(30);
    private const string NomBase = "cockpit.db";
    private const string NomManifeste = "manifeste.json";
    private const string FormatDossier = "yyyy-MM-dd_HHmmss";

    private readonly string _dossier;
    private readonly byte[] _cle;
    private readonly IHorloge _horloge;

    public ServiceSauvegarde(string dossierSauvegardes, byte[] cle, IHorloge horloge)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dossierSauvegardes);
        _dossier = dossierSauvegardes;
        _cle = cle ?? throw new ArgumentNullException(nameof(cle));
        _horloge = horloge ?? throw new ArgumentNullException(nameof(horloge));
        Directory.CreateDirectory(_dossier);
    }

    private string DossierCoffre => Path.Combine(_dossier, "coffre");

    /// <summary>Sauvegarde la base et le coffre, puis supprime les sauvegardes de plus de 30 jours.</summary>
    public InfoSauvegarde Sauvegarder(BaseLocale @base, CoffreFichiers coffre)
    {
        ArgumentNullException.ThrowIfNull(@base);
        ArgumentNullException.ThrowIfNull(coffre);
        var date = _horloge.Maintenant;
        var cible = Path.Combine(_dossier, date.ToString(FormatDossier, CultureInfo.InvariantCulture));
        var temporaire = cible + ".encours";
        if (Directory.Exists(temporaire))
        {
            Directory.Delete(temporaire, recursive: true);
        }

        Directory.CreateDirectory(temporaire);
        @base.ExporterVers(Path.Combine(temporaire, NomBase), _cle);
        CopierCoffre(coffre.Dossier, DossierCoffre);
        File.WriteAllText(Path.Combine(temporaire, NomManifeste),
            JsonSerializer.Serialize(new { date, versionSchema = @base.VersionSchemaActuelle }));
        Directory.Move(temporaire, cible);

        Purger();
        return Lire(cible)!;
    }

    /// <summary>Vrai si une sauvegarde a déjà été faite aujourd'hui (sauvegarde quotidienne).</summary>
    public bool SauvegardeDuJourFaite()
    {
        var aujourdhui = _horloge.Aujourdhui;
        return Lister().Any(s => DateOnly.FromDateTime(s.Date.ToOffset(_horloge.Maintenant.Offset).DateTime) == aujourdhui);
    }

    /// <summary>Sauvegardes disponibles, de la plus récente à la plus ancienne.</summary>
    public IReadOnlyList<InfoSauvegarde> Lister() =>
        Directory.EnumerateDirectories(_dossier)
            .Select(Lire)
            .OfType<InfoSauvegarde>()
            .OrderByDescending(s => s.Date)
            .ToList();

    /// <summary>Supprime les sauvegardes de plus de 30 jours.</summary>
    public int Purger()
    {
        var limite = _horloge.Maintenant - Conservation;
        var anciennes = Lister().Where(s => s.Date < limite).ToList();
        foreach (var s in anciennes)
        {
            Directory.Delete(s.Chemin, recursive: true);
        }

        return anciennes.Count;
    }

    /// <summary>
    /// Restaure une sauvegarde : vérifie qu'elle s'ouvre avec la clé de ce poste, met la base actuelle de côté,
    /// puis la remplace. La base doit être fermée avant l'appel et rouverte après.
    /// </summary>
    /// <returns>Chemin de la copie de la base mise de côté.</returns>
    public string Restaurer(InfoSauvegarde sauvegarde, string cheminBase, string dossierCoffre)
    {
        ArgumentNullException.ThrowIfNull(sauvegarde);
        var source = Path.Combine(sauvegarde.Chemin, NomBase);
        try
        {
            using var verification = BaseLocale.Ouvrir(source, _cle);
            if (verification.VersionSchemaActuelle > BaseLocale.VersionSchema)
            {
                throw new BaseIllisibleException("Cette sauvegarde vient d'une version plus récente de Cockpit. Mettre à jour Cockpit, puis réessayer.");
            }
        }
        catch (BaseIllisibleException ex)
        {
            throw new BaseIllisibleException(
                $"{sauvegarde.Libelle} ne peut pas être restaurée : elle est endommagée ou chiffrée avec une autre clé. " +
                "Votre base actuelle n'a pas été modifiée. Choisir une autre sauvegarde.", ex);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        }

        var miseDeCote = $"{cheminBase}.avant-restauration-{_horloge.Maintenant.ToString(FormatDossier, CultureInfo.InvariantCulture)}";
        if (File.Exists(cheminBase))
        {
            File.Copy(cheminBase, miseDeCote, overwrite: true);
        }

        foreach (var suffixe in new[] { "-wal", "-shm" })
        {
            if (File.Exists(cheminBase + suffixe))
            {
                File.Delete(cheminBase + suffixe);
            }
        }

        File.Copy(source, cheminBase, overwrite: true);
        CopierCoffre(DossierCoffre, dossierCoffre);
        return miseDeCote;
    }

    private static InfoSauvegarde? Lire(string dossier)
    {
        var nom = Path.GetFileName(dossier);
        var fichier = Path.Combine(dossier, NomBase);
        if (!DateTime.TryParseExact(nom, FormatDossier, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            || !File.Exists(fichier) || !File.Exists(Path.Combine(dossier, NomManifeste)))
        {
            return null;
        }

        using var manifeste = JsonDocument.Parse(File.ReadAllText(Path.Combine(dossier, NomManifeste)));
        var date = manifeste.RootElement.GetProperty("date").GetDateTimeOffset();
        return new InfoSauvegarde(dossier, date, new FileInfo(fichier).Length);
    }

    private static void CopierCoffre(string source, string cible)
    {
        if (!Directory.Exists(source))
        {
            return;
        }

        foreach (var fichier in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".tmp", StringComparison.Ordinal)))
        {
            var destination = Path.Combine(cible, Path.GetRelativePath(source, fichier));
            if (!File.Exists(destination))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(fichier, destination);
            }
        }
    }
}
