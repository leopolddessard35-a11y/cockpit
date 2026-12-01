using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Cockpit.Infrastructure.Stockage;

/// <summary>
/// Base locale de Cockpit : un seul fichier SQLite chiffré par SQLCipher (AES-256), en mode WAL,
/// avec index plein texte FTS5 et journal d'opérations (CDC §8, §9, §11).
/// </summary>
/// <remarks>
/// La clé de 256 bits est aléatoire et protégée par DPAPI ou Windows Hello côté hôte Windows :
/// elle est passée telle quelle (clé brute), sans dérivation de mot de passe.
/// </remarks>
public sealed class BaseLocale : IDisposable
{
    /// <summary>Version du schéma attendue par ce code.</summary>
    public const int VersionSchema = 2;

    private const int SqliteNotADb = 26;
    private static readonly HashSet<string> PragmasLisibles =
        ["journal_mode", "foreign_keys", "synchronous", "user_version", "cipher_version"];

    private readonly SqliteConnection _connexion;
    private SqliteTransaction? _transaction;

    static BaseLocale() => SQLitePCL.Batteries_V2.Init();

    private BaseLocale(SqliteConnection connexion, string versionChiffrement)
    {
        _connexion = connexion;
        VersionChiffrement = versionChiffrement;
        Recherche = new IndexRecherche(this);
        Journal = new JournalOperations(this);
    }

    /// <summary>Version de SQLCipher chargée (vide si la bibliothèque n'est pas la bonne).</summary>
    public string VersionChiffrement { get; }

    public int VersionSchemaActuelle => int.Parse(LirePragma("user_version"), CultureInfo.InvariantCulture);

    public IndexRecherche Recherche { get; }

    public JournalOperations Journal { get; }

    /// <summary>Ouvre la base, ou la crée si le fichier n'existe pas, puis applique le schéma.</summary>
    /// <exception cref="BaseIllisibleException">Clé incorrecte ou fichier illisible.</exception>
    public static BaseLocale Ouvrir(string chemin, byte[] cle)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(chemin);
        ArgumentNullException.ThrowIfNull(cle);
        if (cle.Length != 32)
        {
            throw new ArgumentException("La clé de chiffrement doit faire 256 bits (32 octets).", nameof(cle));
        }

        var dossier = Path.GetDirectoryName(Path.GetFullPath(chemin));
        if (!string.IsNullOrEmpty(dossier))
        {
            Directory.CreateDirectory(dossier);
        }

        var connexion = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = chemin,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString());

        try
        {
            connexion.Open();
            // La clé doit être donnée avant toute autre instruction.
            Executer(connexion, $"PRAGMA key = \"x'{Convert.ToHexString(cle)}'\";");
            var version = Convert.ToString(Scalaire(connexion, "PRAGMA cipher_version;"), CultureInfo.InvariantCulture) ?? "";
            if (string.IsNullOrWhiteSpace(version))
            {
                throw new BaseIllisibleException(
                    "Le module de chiffrement n'est pas disponible : la base ne sera pas créée en clair. " +
                    "Réinstaller Cockpit pour rétablir le module, puis relancer l'application.");
            }

            VerifierLecture(connexion);
            Executer(connexion, "PRAGMA journal_mode = WAL; PRAGMA synchronous = FULL; PRAGMA foreign_keys = ON;");
            Migrations.Appliquer(connexion);
            return new BaseLocale(connexion, version);
        }
        catch
        {
            connexion.Dispose();
            throw;
        }
    }

    /// <summary>Lit un réglage SQLite parmi une liste autorisée (diagnostic et tests).</summary>
    public string LirePragma(string nom)
    {
        if (!PragmasLisibles.Contains(nom))
        {
            throw new ArgumentException($"Le réglage « {nom} » n'est pas consultable.", nameof(nom));
        }

        using var commande = Commande($"PRAGMA {nom};");
        return Convert.ToString(commande.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "";
    }

    /// <summary>Reporte le contenu du fichier WAL dans la base (avant une sauvegarde, par exemple).</summary>
    public void Checkpoint()
    {
        using var commande = Commande("PRAGMA wal_checkpoint(TRUNCATE);");
        commande.ExecuteNonQuery();
    }

    public void Dispose() => _connexion.Dispose();

    /// <summary>
    /// Exécute les écritures dans une transaction : tout ou rien. Une transaction déjà ouverte est réutilisée,
    /// ce qui permet d'imbriquer les appels.
    /// </summary>
    public void EnTransaction(Action ecritures)
    {
        ArgumentNullException.ThrowIfNull(ecritures);
        if (_transaction is not null)
        {
            ecritures();
            return;
        }

        _transaction = _connexion.BeginTransaction();
        try
        {
            ecritures();
            _transaction.Commit();
        }
        catch
        {
            _transaction.Rollback();
            throw;
        }
        finally
        {
            _transaction.Dispose();
            _transaction = null;
        }
    }

    /// <summary>Commande liée à la transaction en cours, s'il y en a une.</summary>
    internal SqliteCommand Commande(string sql)
    {
        var commande = _connexion.CreateCommand();
        commande.CommandText = sql;
        commande.Transaction = _transaction;
        return commande;
    }

    /// <summary>Copie chiffrée de la base vers un autre fichier, avec la même clé (sauvegarde).</summary>
    internal void ExporterVers(string chemin, byte[] cle)
    {
        Checkpoint();
        using var attacher = Commande($"ATTACH DATABASE $chemin AS sauvegarde KEY \"x'{Convert.ToHexString(cle)}'\";");
        attacher.Parameters.AddWithValue("$chemin", chemin);
        attacher.ExecuteNonQuery();
        try
        {
            using var exporter = Commande("SELECT sqlcipher_export('sauvegarde');");
            exporter.ExecuteNonQuery();
            using var version = Commande($"PRAGMA sauvegarde.user_version = {VersionSchemaActuelle};");
            version.ExecuteNonQuery();
        }
        finally
        {
            using var detacher = Commande("DETACH DATABASE sauvegarde;");
            detacher.ExecuteNonQuery();
        }
    }

    internal static void Executer(SqliteConnection connexion, string sql, SqliteTransaction? transaction = null)
    {
        using var commande = connexion.CreateCommand();
        commande.CommandText = sql;
        commande.Transaction = transaction;
        commande.ExecuteNonQuery();
    }

    internal static object? Scalaire(SqliteConnection connexion, string sql)
    {
        using var commande = connexion.CreateCommand();
        commande.CommandText = sql;
        return commande.ExecuteScalar();
    }

    private static void VerifierLecture(SqliteConnection connexion)
    {
        try
        {
            Scalaire(connexion, "SELECT count(*) FROM sqlite_master;");
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteNotADb)
        {
            throw new BaseIllisibleException(
                "La base Cockpit n'a pas pu être ouverte : la clé de ce poste ne correspond pas, ou le fichier est endommagé. " +
                "Vos données ne sont pas perdues. Restaurer la dernière sauvegarde depuis les Réglages, ou réessayer après avoir redémarré Windows.",
                ex);
        }
    }
}
