using Cockpit.Application.Evenements;
using Cockpit.Application.Projets;
using Cockpit.Application.Saisie;
using Cockpit.Application.TableauDeBord;
using Cockpit.Domain.Projets;
using Cockpit.Infrastructure.Tests.Outils;

namespace Cockpit.Application.Tests.Saisie;

/// <summary>
/// Livraison → PV → facturation (décision A49) : « livraison » ou « à livrer » appelle un PV ; une fois le PV signé,
/// un rappel dit de prévenir la collègue qui facture.
/// </summary>
public sealed class LivraisonsTests : IDisposable
{
    private readonly BaseTemporaire _b = new();
    private readonly ServiceSaisie _saisie;
    private readonly ServiceVues _vues;
    private readonly ServiceTableauDeBord _tableau;
    private readonly Guid _projet;

    public LivraisonsTests()
    {
        _saisie = new ServiceSaisie(_b.Entrepot, _b.Horloge, new BusEvenements());
        _tableau = new ServiceTableauDeBord(_b.Entrepot, _b.Horloge, () => FournisseurCalendrier.Construire(_b.Entrepot));
        _vues = new ServiceVues(_b.Entrepot, _b.Horloge, _tableau);
        var client = Guid.Parse(_saisie.EnregistrerClient(new SaisieClient(null, "Reporters sans frontières", ["rsf.example"], 3, 3)).Id!);
        _projet = Guid.Parse(_saisie.EnregistrerProjet(new SaisieProjet(null, "RSF", client, "Libre", "actif", 0, [], null, 85, 100, 5, true, "run")).Id!);
        _saisie.EnregistrerReglages(new SaisieReglages("Léopold", ["moi@aidimpact.example"], false, false, "Julie"));
    }

    public void Dispose() => _b.Dispose();

    private Guid Jalon(string libelle, string date = "2026-11-27", string type = "jalon", bool atteint = false, string? typePv = null, Guid? devis = null, bool sansPv = false, bool facturable = true) =>
        Guid.Parse(_saisie.EnregistrerJalon(new SaisieJalon(null, _projet, libelle, DateOnly.Parse(date), type, atteint, true, null, typePv, devis, sansPv, facturable)).Id!);

    private Domain.Projets.Jalon Lire(Guid id) => _b.Entrepot.Lire<Domain.Projets.Jalon>(id)!;

    private ServiceSaisie Saisie => _saisie;

    [Fact]
    public void Une_livraison_passee_sans_pv_apparait_a_emettre_au_tableau_de_bord()
    {
        Jalon("Livraison lot 2");
        Jalon("COPIL trimestriel");
        Jalon("Livraison lot 3", "2026-12-20");

        var livraison = Assert.Single(_tableau.Construire().Livraisons);

        Assert.Equal("pv-a-emettre", livraison.Etat);
        Assert.Equal("RSF", livraison.Projet);
        Assert.StartsWith("PV de recette à émettre pour « Livraison lot 2 »", livraison.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Suit_toute_la_chaine_jusqu_a_la_facturation_et_prepare_le_message_pour_Julie()
    {
        var jalon = Jalon("Livraison lot 2");
        var devis = Guid.Parse(_saisie.EnregistrerAvenant(new SaisieAvenant(null, _projet, "Évolutions 2027-1", 9, true, "devis", "D-2026-014")).Id!);
        _saisie.EnregistrerJalon(new SaisieJalon(jalon, _projet, "Livraison lot 2", DateOnly.Parse("2026-11-27"), "jalon", false, true, null, null, devis));

        var envoye = _saisie.AvancerLivraison(new SaisieLivraison(jalon, "pv-envoye"));
        Assert.Contains("une attente de signature est ouverte", envoye.Message, StringComparison.Ordinal);
        var attente = Assert.Single(_b.Entrepot.Lister<Attente>());
        Assert.Equal("Signature du PV de recette de « Livraison lot 2 »", attente.Attendu);
        Assert.Equal(jalon, attente.JalonId);
        Assert.Empty(_tableau.Construire().Livraisons);   // en attente du client : c'est une attente, plus un rappel

        var signe = _saisie.AvancerLivraison(new SaisieLivraison(jalon, "pv-signe", Numero: "PV-2026-031"));
        Assert.Equal("PV de recette signé le mardi 01/12. Il reste à dire à Julie de facturer.", signe.Message);
        Assert.True(_b.Entrepot.Lister<Attente>().Single().Close);
        var rappel = Assert.Single(_tableau.Construire().Livraisons);
        Assert.Equal("facturation", rappel.Etat);
        Assert.Contains("dire à Julie de facturer « Livraison lot 2 »", rappel.Message, StringComparison.Ordinal);
        Assert.Equal("D-2026-014", rappel.Devis);
        Assert.StartsWith("Bonjour Julie,", rappel.Copie, StringComparison.Ordinal);
        Assert.Contains("devis D-2026-014", rappel.Copie, StringComparison.Ordinal);

        _saisie.AvancerLivraison(new SaisieLivraison(jalon, "facturation-demandee"));
        Assert.Empty(_tableau.Construire().Livraisons);
        Assert.Equal("terminee", _vues.Fiche(_projet).Jalons.Single().EtatLivraison);
        Assert.Equal("PV-2026-031", _vues.Fiche(_projet).Jalons.Single().PvNumero);
    }

    [Fact]
    public void Ne_laisse_pas_demander_la_facturation_avant_la_signature_du_pv()
    {
        var jalon = Jalon("Livraison lot 2");

        var erreur = Assert.Throws<SaisieInvalideException>(() => _saisie.AvancerLivraison(new SaisieLivraison(jalon, "facturation-demandee")));

        Assert.Contains("n'est pas encore signé", erreur.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Permet_de_revenir_d_une_etape_en_arriere_et_rouvre_l_attente()
    {
        var jalon = Jalon("Livraison lot 2");
        _saisie.AvancerLivraison(new SaisieLivraison(jalon, "pv-envoye"));
        _saisie.AvancerLivraison(new SaisieLivraison(jalon, "pv-signe"));
        _saisie.AvancerLivraison(new SaisieLivraison(jalon, "facturation-demandee"));

        _saisie.AvancerLivraison(new SaisieLivraison(jalon, "retour"));
        Assert.Equal("facturation", _vues.Fiche(_projet).Jalons.Single().EtatLivraison);

        _saisie.AvancerLivraison(new SaisieLivraison(jalon, "retour"));
        Assert.Equal("pv-attendu", _vues.Fiche(_projet).Jalons.Single().EtatLivraison);
        Assert.Single(_b.Entrepot.Lister<Attente>(), a => !a.Close);   // la signature est de nouveau attendue

        _saisie.AvancerLivraison(new SaisieLivraison(jalon, "retour"));
        Assert.Equal("pv-a-emettre", _vues.Fiche(_projet).Jalons.Single().EtatLivraison);
        Assert.DoesNotContain(_b.Entrepot.Lister<Attente>(), a => !a.Close);

        Assert.Throws<SaisieInvalideException>(() => _saisie.AvancerLivraison(new SaisieLivraison(jalon, "retour")));
    }

    [Fact]
    public void Une_exception_sans_pv_ou_non_facturable_ne_declenche_pas_les_rappels()
    {
        var sans = Jalon("Livraison lot 1", sansPv: true);
        var nonFacturee = Jalon("Livraison lot 2", facturable: false);

        Assert.Single(_tableau.Construire().Livraisons);   // seul « lot 2 » appelle encore un PV à émettre
        _saisie.AvancerLivraison(new SaisieLivraison(nonFacturee, "pv-signe"));
        Assert.Empty(_tableau.Construire().Livraisons);   // PV signé et rien à facturer : plus de rappel
        Assert.Throws<SaisieInvalideException>(() => _saisie.AvancerLivraison(new SaisieLivraison(sans, "pv-envoye")));
    }

    [Fact]
    public void Declarer_une_livraison_sans_pv_ferme_son_attente()
    {
        var jalon = Jalon("Livraison lot 2");
        _saisie.AvancerLivraison(new SaisieLivraison(jalon, "pv-envoye"));

        _saisie.EnregistrerJalon(new SaisieJalon(jalon, _projet, "Livraison lot 2", DateOnly.Parse("2026-11-27"), "jalon", false, true, SansPv: true));

        Assert.All(_b.Entrepot.Lister<Attente>(), a => Assert.True(a.Close));
    }

    [Fact]
    public void Montre_dans_la_fiche_le_type_de_pv_deduit_et_le_choix_de_l_utilisateur()
    {
        Jalon("Livraison en recette du lot 2");
        Jalon("MEP du lot 2", "2026-12-17", "livraison");
        Jalon("Livraison lot 4", typePv: "mep");

        var jalons = _vues.Fiche(_projet).Jalons.ToDictionary(j => j.Libelle);

        Assert.Equal("recette", jalons["Livraison en recette du lot 2"].TypePv);
        Assert.Equal("mep", jalons["MEP du lot 2"].TypePv);
        Assert.Equal("mep", jalons["Livraison lot 4"].TypePv);
        Assert.Equal("mep", jalons["Livraison lot 4"].TypePvChoisi);
        Assert.Null(jalons["Livraison en recette du lot 2"].TypePvChoisi);
    }

    [Fact]
    public void Refuse_un_devis_d_un_autre_projet()
    {
        var client = Guid.Parse(_saisie.EnregistrerClient(new SaisieClient(null, "FHW", [], 3, 3)).Id!);
        var autre = Guid.Parse(_saisie.EnregistrerProjet(new SaisieProjet(null, "FHW", client, "Libre", "actif", 0, [], null, 85, 100, 5, true)).Id!);
        var devisAutre = Guid.Parse(_saisie.EnregistrerAvenant(new SaisieAvenant(null, autre, "Paramétrage", 5, true, "devis", "D-1")).Id!);

        var erreur = Assert.Throws<SaisieInvalideException>(() => Jalon("Livraison lot 2", devis: devisAutre));

        Assert.Equal("devisId", erreur.Champ);
    }

    [Fact]
    public void Refuse_deux_devis_de_meme_numero_dans_un_projet()
    {
        _saisie.EnregistrerAvenant(new SaisieAvenant(null, _projet, "Lot 1", 5, true, "devis", "D-2026-014"));

        var erreur = Assert.Throws<SaisieInvalideException>(() => _saisie.EnregistrerAvenant(new SaisieAvenant(null, _projet, "Lot 2", 6, false, "devis", "d-2026-014")));

        Assert.Equal("numero", erreur.Champ);
    }
}
