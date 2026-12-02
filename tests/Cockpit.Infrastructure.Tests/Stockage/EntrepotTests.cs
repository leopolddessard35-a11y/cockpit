using System.Text;
using Cockpit.Domain.Import;
using Cockpit.Domain.Projets;
using Cockpit.Infrastructure.Stockage;
using Cockpit.Infrastructure.Tests.Outils;

namespace Cockpit.Infrastructure.Tests.Stockage;

/// <summary>Entrepôt des entités : persistance, journal des champs modifiés, suppression logique 30 jours (CDC §9).</summary>
public sealed class EntrepotTests : IDisposable
{
    private readonly BaseTemporaire _b = new();
    private static readonly Guid ProjetId = Guid.NewGuid();

    public void Dispose() => _b.Dispose();

    private static Echange UnEchange() => new()
    {
        ProjetId = ProjetId,
        Type = TypeEchange.Mail,
        Sens = Sens.Recu,
        Date = new DateTimeOffset(2026, 11, 30, 9, 12, 0, TimeSpan.FromHours(1)),
        Expediteur = new Adresse("Hélène Brun", "helene.brun@cordier-logistique.example"),
        Destinataires = [new Adresse("Léopold", "leopold@cabinet-conseil.example")],
        Objet = "TR: Demande de changement DC-07",
        Texte = "Pouvez-vous chiffrer ?",
        Empreinte = "mid:dc07@x",
        FilId = Guid.NewGuid(),
        ImportId = Guid.NewGuid(),
        EmpreinteOriginal = "sha256:" + new string('a', 64),
        PiecesJointes = [new PieceJointe("besoin.txt", 20, "sha256:" + new string('b', 64))],
    };

    [Fact]
    public void Enregistre_et_relit_une_entite_complete_apres_reouverture()
    {
        var echange = UnEchange();
        _b.Entrepot.Enregistrer(echange);

        _b.Rouvrir();
        var relu = _b.Entrepot.Lire<Echange>(echange.Id);

        Assert.NotNull(relu);
        Assert.Equal(echange.Expediteur, relu.Expediteur);
        Assert.Equal(echange.Destinataires, relu.Destinataires);
        Assert.Equal(echange.PiecesJointes, relu.PiecesJointes);
        Assert.Equal(echange.Date, relu.Date);
        Assert.Equal(Sens.Recu, relu.Sens);
    }

    [Fact]
    public void Consigne_chaque_champ_a_la_creation_puis_seulement_les_champs_modifies()
    {
        var tache = new Tache { ProjetId = ProjetId, Titre = "Chiffrer DC-07", Echeance = new DateOnly(2026, 12, 3) };
        _b.Entrepot.Enregistrer(tache);
        var apresCreation = _b.Base.Journal.Lister().Count;

        _b.Entrepot.Enregistrer(tache with { Faite = true, FaiteLe = new DateOnly(2026, 12, 2) });
        var modifications = _b.Base.Journal.Lister().Skip(apresCreation).ToList();

        Assert.True(apresCreation >= 5);
        Assert.Equal(["Faite", "FaiteLe"], modifications.Select(o => o.Champ));
        Assert.All(modifications, o => Assert.Equal("tache", o.Entite));
        Assert.Equal("true", modifications[0].Valeur);
    }

    [Fact]
    public void N_ecrit_rien_au_journal_si_rien_ne_change()
    {
        var tache = new Tache { Titre = "Saisie rapide" };
        _b.Entrepot.Enregistrer(tache);
        var avant = _b.Base.Journal.Lister().Count;

        _b.Entrepot.Enregistrer(tache);

        Assert.Equal(avant, _b.Base.Journal.Lister().Count);
    }

    [Fact]
    public void Liste_par_projet_grace_a_l_index()
    {
        var autre = new Tache { ProjetId = Guid.NewGuid(), Titre = "Autre projet" };
        var sansProjet = new Tache { Titre = "Sans projet" };
        var mienne = new Tache { ProjetId = ProjetId, Titre = "Ce projet" };
        foreach (var t in new[] { autre, sansProjet, mienne })
        {
            _b.Entrepot.Enregistrer(t);
        }

        Assert.Equal([mienne.Id], _b.Entrepot.ListerParProjet<Tache>(ProjetId).Select(t => t.Id));
        Assert.Equal(3, _b.Entrepot.Lister<Tache>().Count);
    }

    [Fact]
    public void Supprime_logiquement_puis_restaure()
    {
        var echange = UnEchange();
        _b.Entrepot.Enregistrer(echange);
        _b.Entrepot.IndexerTexte("echange", echange.Id, echange.Texte);

        _b.Entrepot.Supprimer<Echange>(echange.Id);

        Assert.Null(_b.Entrepot.Lire<Echange>(echange.Id));
        Assert.Empty(_b.Entrepot.ListerParProjet<Echange>(ProjetId));
        Assert.Empty(_b.Base.Recherche.Chercher("chiffrer"));
        Assert.Equal("supprime_le", _b.Base.Journal.Lister()[^1].Champ);

        _b.Entrepot.Restaurer<Echange>(echange.Id);
        Assert.NotNull(_b.Entrepot.Lire<Echange>(echange.Id));
    }

    [Fact]
    public void Purge_definitivement_apres_30_jours_seulement()
    {
        var tache = new Tache { Titre = "À jeter" };
        _b.Entrepot.Enregistrer(tache);
        _b.Entrepot.Supprimer<Tache>(tache.Id);

        _b.Horloge.Avancer(TimeSpan.FromDays(29));
        Assert.Equal(0, _b.Entrepot.PurgerCorbeille());
        _b.Entrepot.Restaurer<Tache>(tache.Id);
        _b.Entrepot.Supprimer<Tache>(tache.Id);

        _b.Horloge.Avancer(TimeSpan.FromDays(31));
        Assert.Equal(1, _b.Entrepot.PurgerCorbeille());
        Assert.Throws<InvalidOperationException>(() => _b.Entrepot.Restaurer<Tache>(tache.Id));
    }

    [Fact]
    public void Annule_toutes_les_ecritures_d_une_transaction_en_echec()
    {
        var avant = _b.Base.Journal.Lister().Count;

        Assert.Throws<InvalidOperationException>(() => _b.Entrepot.EnTransaction(() =>
        {
            _b.Entrepot.Enregistrer(new Tache { Titre = "Créée puis annulée" });
            _b.Entrepot.IndexerEmpreinte("mid:x", Guid.NewGuid(), Guid.NewGuid());
            throw new InvalidOperationException("Panne simulée");
        }));

        Assert.Empty(_b.Entrepot.Lister<Tache>());
        Assert.Null(_b.Entrepot.ElementParEmpreinte("mid:x"));
        Assert.Equal(avant, _b.Base.Journal.Lister().Count);
    }

    [Fact]
    public void Indexe_les_empreintes_et_les_fils()
    {
        var element = Guid.NewGuid();
        var fil = Guid.NewGuid();
        _b.Entrepot.IndexerEmpreinte("mid:dc07@x", element, Guid.NewGuid());
        _b.Entrepot.IndexerFil(fil, "dc07@x", Objet.Cle("RE: DC-07"));

        Assert.Equal(element, _b.Entrepot.ElementParEmpreinte("mid:dc07@x"));
        Assert.Equal(fil, _b.Entrepot.FilParMessageId("dc07@x"));
        Assert.Equal(fil, _b.Entrepot.FilParObjet(Objet.Cle("dc-07")));

        _b.Entrepot.RetirerEmpreinte("mid:dc07@x");
        Assert.Null(_b.Entrepot.ElementParEmpreinte("mid:dc07@x"));
    }

    /// <summary>Windows interdit de lire un fichier que SQLite garde ouvert, sauf à partager l'accès.</summary>
    private static byte[] LireSansVerrou(string chemin)
    {
        using var flux = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var memoire = new MemoryStream();
        flux.CopyTo(memoire);
        return memoire.ToArray();
    }

    [Fact]
    public void Stocke_les_donnees_chiffrees_sur_le_disque()
    {
        _b.Entrepot.Enregistrer(UnEchange());
        _b.Base.Checkpoint();

        Assert.DoesNotContain("helene.brun", Encoding.UTF8.GetString(LireSansVerrou(_b.CheminBase)));
    }

    [Fact]
    public void Refuse_de_lister_par_projet_un_type_sans_projet()
    {
        Assert.Throws<InvalidOperationException>(() => _b.Entrepot.ListerParProjet<Client>(ProjetId));
    }
}
