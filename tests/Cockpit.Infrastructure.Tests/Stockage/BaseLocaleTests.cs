using System.Security.Cryptography;
using System.Text;
using Cockpit.Domain.Journal;
using Cockpit.Infrastructure.Stockage;

namespace Cockpit.Infrastructure.Tests.Stockage;

/// <summary>
/// Prototype de la base locale (phase 0) : SQLCipher AES-256, FTS5, WAL, journal d'opérations (CDC §8, §9, §11).
/// Tests d'intégration sur de vrais fichiers, dans un dossier temporaire.
/// </summary>
public sealed class BaseLocaleTests : IDisposable
{
    private readonly string _dossier = Directory.CreateTempSubdirectory("cockpit-tests-").FullName;
    private readonly byte[] _cle = RandomNumberGenerator.GetBytes(32);
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private string Chemin => Path.Combine(_dossier, "cockpit.db");

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_dossier, recursive: true);
    }

    [Fact]
    public void Utilise_bien_SQLCipher()
    {
        using var db = BaseLocale.Ouvrir(Chemin, _cle);

        Assert.False(string.IsNullOrWhiteSpace(db.VersionChiffrement));
    }

    [Fact]
    public void Chiffre_le_fichier_sur_le_disque()
    {
        const string secret = "Demande de changement DC-07 confidentielle";
        using (var db = BaseLocale.Ouvrir(Chemin, _cle))
        {
            db.Recherche.Indexer("echange", Guid.NewGuid(), secret);
            db.Checkpoint();
        }
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var octets = File.ReadAllBytes(Chemin);
        Assert.False(Encoding.ASCII.GetString(octets, 0, 15) == "SQLite format 3", "L'en-tête SQLite en clair trahit une base non chiffrée.");
        Assert.DoesNotContain("DC-07", Encoding.UTF8.GetString(octets));
    }

    [Fact]
    public void Relit_les_donnees_avec_la_bonne_cle()
    {
        var id = Guid.NewGuid();
        using (var db = BaseLocale.Ouvrir(Chemin, _cle))
        {
            db.Recherche.Indexer("echange", id, "Validation de la spécification Déclaration");
        }

        using var relue = BaseLocale.Ouvrir(Chemin, _cle);
        Assert.Equal([id], relue.Recherche.Chercher("specification").Select(r => r.EntiteId));
    }

    [Fact]
    public void Signale_clairement_une_mauvaise_cle()
    {
        using (BaseLocale.Ouvrir(Chemin, _cle))
        {
        }
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var erreur = Assert.Throws<BaseIllisibleException>(() => BaseLocale.Ouvrir(Chemin, RandomNumberGenerator.GetBytes(32)));

        Assert.Contains("n'a pas pu être ouverte", erreur.Message);
        Assert.Contains("Restaurer", erreur.Message);
    }

    [Fact]
    public void Refuse_une_cle_qui_n_est_pas_de_256_bits()
    {
        Assert.Throws<ArgumentException>(() => BaseLocale.Ouvrir(Chemin, new byte[16]));
    }

    [Fact]
    public void Active_le_mode_WAL_et_les_cles_etrangeres()
    {
        using var db = BaseLocale.Ouvrir(Chemin, _cle);

        Assert.Equal("wal", db.LirePragma("journal_mode"));
        Assert.Equal("1", db.LirePragma("foreign_keys"));
    }

    [Fact]
    public void Applique_le_schema_une_seule_fois()
    {
        using (var db = BaseLocale.Ouvrir(Chemin, _cle))
        {
            Assert.Equal(BaseLocale.VersionSchema, db.VersionSchemaActuelle);
        }

        using var relue = BaseLocale.Ouvrir(Chemin, _cle);
        Assert.Equal(BaseLocale.VersionSchema, relue.VersionSchemaActuelle);
    }

    [Fact]
    public void Cherche_en_plein_texte_sans_tenir_compte_des_accents_ni_de_la_casse()
    {
        using var db = BaseLocale.Ouvrir(Chemin, _cle);
        var mail = Guid.NewGuid();
        var capture = Guid.NewGuid();
        db.Recherche.Indexer("echange", mail, "Échéance de la recette Facturation repoussée");
        db.Recherche.Indexer("echange", capture, "Test T-14 – Création de commande – Erreur 500");

        Assert.Equal([mail], db.Recherche.Chercher("echeance").Select(r => r.EntiteId));
        Assert.Equal([capture], db.Recherche.Chercher("CREATION commande").Select(r => r.EntiteId));
        Assert.Empty(db.Recherche.Chercher("avenant"));
    }

    [Fact]
    public void Ne_plante_pas_sur_une_recherche_avec_des_caracteres_speciaux()
    {
        using var db = BaseLocale.Ouvrir(Chemin, _cle);
        db.Recherche.Indexer("echange", Guid.NewGuid(), "Remise \"exceptionnelle\" (lot 2)");

        Assert.Single(db.Recherche.Chercher("\"exceptionnelle\" (lot"));
        Assert.Empty(db.Recherche.Chercher("   "));
    }

    [Fact]
    public void Remplace_l_index_d_une_entite_reindexee()
    {
        using var db = BaseLocale.Ouvrir(Chemin, _cle);
        var id = Guid.NewGuid();
        db.Recherche.Indexer("echange", id, "Texte OCR erroné");
        db.Recherche.Indexer("echange", id, "Texte OCR corrigé");

        Assert.Empty(db.Recherche.Chercher("errone"));
        Assert.Single(db.Recherche.Chercher("corrige"));
    }

    [Fact]
    public void Conserve_le_journal_d_operations_dans_l_ordre_de_l_horloge()
    {
        var heure = T0;
        var horloge = new HorlogeHybride("poste-a", () => heure);
        var projet = Guid.NewGuid();
        using (var db = BaseLocale.Ouvrir(Chemin, _cle))
        {
            db.Journal.Ajouter(Operation.Nouvelle(horloge, "projet", projet, "nom", "\"Portail Fournisseurs\""));
            heure = T0.AddMinutes(-5); // l'heure système recule
            db.Journal.Ajouter(Operation.Nouvelle(horloge, "projet", projet, "budget_prevu", "120"));
        }

        using var relue = BaseLocale.Ouvrir(Chemin, _cle);
        var operations = relue.Journal.Lister();

        Assert.Equal(["nom", "budget_prevu"], operations.Select(o => o.Champ));
        Assert.True(operations[0].Horloge < operations[1].Horloge);
        Assert.All(operations, o => Assert.Equal("poste-a", o.Horloge.Appareil));
        Assert.Equal("120", operations[1].Valeur);
    }

    [Fact]
    public void Lit_le_journal_a_partir_d_un_horodatage()
    {
        var horloge = new HorlogeHybride("poste-a", () => T0);
        using var db = BaseLocale.Ouvrir(Chemin, _cle);
        var premiere = Operation.Nouvelle(horloge, "projet", Guid.NewGuid(), "nom", "\"A\"");
        var seconde = Operation.Nouvelle(horloge, "projet", Guid.NewGuid(), "nom", "\"B\"");
        db.Journal.Ajouter(premiere);
        db.Journal.Ajouter(seconde);

        Assert.Equal([seconde.Id], db.Journal.Lister(apres: premiere.Horloge).Select(o => o.Id));
    }

    [Fact]
    public void Ignore_une_operation_deja_enregistree()
    {
        var horloge = new HorlogeHybride("poste-a", () => T0);
        using var db = BaseLocale.Ouvrir(Chemin, _cle);
        var operation = Operation.Nouvelle(horloge, "projet", Guid.NewGuid(), "nom", "\"A\"");

        Assert.True(db.Journal.Ajouter(operation));
        Assert.False(db.Journal.Ajouter(operation));
        Assert.Single(db.Journal.Lister());
    }
}
