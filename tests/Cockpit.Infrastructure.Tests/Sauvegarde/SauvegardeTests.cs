using System.Security.Cryptography;
using System.Text;
using Cockpit.Domain.Projets;
using Cockpit.Infrastructure.Sauvegarde;
using Cockpit.Infrastructure.Stockage;
using Cockpit.Infrastructure.Tests.Outils;

namespace Cockpit.Infrastructure.Tests.Sauvegarde;

/// <summary>Sauvegarde quotidienne chiffrée, 30 jours de conservation, restauration sans perte (CDC §11).</summary>
public sealed class SauvegardeTests : IDisposable
{
    private readonly BaseTemporaire _b = new();
    private readonly ServiceSauvegarde _service;

    public SauvegardeTests() => _service = new ServiceSauvegarde(Path.Combine(_b.Dossier, "Sauvegardes"), _b.Cle, _b.Horloge);

    public void Dispose() => _b.Dispose();

    [Fact]
    public void Produit_une_copie_chiffree_qui_se_rouvre_avec_la_cle()
    {
        _b.Entrepot.Enregistrer(new Tache { Titre = "Chiffrer la DC-07 confidentielle" });

        var sauvegarde = _service.Sauvegarder(_b.Base, _b.Coffre);

        var fichier = Path.Combine(sauvegarde.Chemin, "cockpit.db");
        Assert.DoesNotContain("confidentielle", Encoding.UTF8.GetString(File.ReadAllBytes(fichier)));
        using var copie = BaseLocale.Ouvrir(fichier, _b.Cle);
        Assert.Equal(BaseLocale.VersionSchema, copie.VersionSchemaActuelle);
        Assert.Throws<BaseIllisibleException>(() => BaseLocale.Ouvrir(fichier, RandomNumberGenerator.GetBytes(32)).Dispose());
        Assert.StartsWith("Sauvegarde du 01/12/2026 à 09 h 00", sauvegarde.Libelle);
    }

    [Fact]
    public void Sait_si_la_sauvegarde_du_jour_est_faite()
    {
        Assert.False(_service.SauvegardeDuJourFaite());

        _service.Sauvegarder(_b.Base, _b.Coffre);

        Assert.True(_service.SauvegardeDuJourFaite());
        _b.Horloge.Avancer(TimeSpan.FromDays(1));
        Assert.False(_service.SauvegardeDuJourFaite());
    }

    [Fact]
    public void Conserve_30_jours_de_sauvegardes()
    {
        for (var jour = 0; jour < 35; jour++)
        {
            _service.Sauvegarder(_b.Base, _b.Coffre);
            _b.Horloge.Avancer(TimeSpan.FromDays(1));
        }

        var sauvegardes = _service.Lister();
        Assert.Equal(31, sauvegardes.Count);
        Assert.True(sauvegardes[0].Date > sauvegardes[^1].Date);
    }

    [Fact]
    public void Restaure_les_donnees_et_met_la_base_actuelle_de_cote()
    {
        var tache = new Tache { Titre = "Avant" };
        _b.Entrepot.Enregistrer(tache);
        var piece = _b.Coffre.Deposer(Encoding.UTF8.GetBytes("Original du mail"));
        var sauvegarde = _service.Sauvegarder(_b.Base, _b.Coffre);
        _b.Entrepot.Enregistrer(tache with { Titre = "Après" });
        Directory.Delete(_b.Coffre.Dossier, recursive: true);

        _b.Base.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var miseDeCote = _service.Restaurer(sauvegarde, _b.CheminBase, _b.Coffre.Dossier);
        _b.Rouvrir();

        Assert.Equal("Avant", _b.Entrepot.Lire<Tache>(tache.Id)?.Titre);
        Assert.True(File.Exists(miseDeCote));
        Assert.Equal("Original du mail", Encoding.UTF8.GetString(_b.Coffre.Lire(piece)));
    }

    [Fact]
    public void Refuse_une_sauvegarde_endommagee_sans_toucher_a_la_base_actuelle()
    {
        _b.Entrepot.Enregistrer(new Tache { Titre = "Donnée actuelle" });
        var sauvegarde = _service.Sauvegarder(_b.Base, _b.Coffre);
        File.WriteAllBytes(Path.Combine(sauvegarde.Chemin, "cockpit.db"), RandomNumberGenerator.GetBytes(8192));
        _b.Base.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var erreur = Assert.Throws<BaseIllisibleException>(() => _service.Restaurer(sauvegarde, _b.CheminBase, _b.Coffre.Dossier));

        Assert.Contains("Votre base actuelle n'a pas été modifiée. Choisir une autre sauvegarde.", erreur.Message);
        _b.Rouvrir();
        Assert.Equal("Donnée actuelle", Assert.Single(_b.Entrepot.Lister<Tache>()).Titre);
    }
}
