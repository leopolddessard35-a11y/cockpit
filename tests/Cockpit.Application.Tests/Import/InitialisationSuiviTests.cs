using Cockpit.Application.Import;
using Cockpit.Application.Ports;
using Cockpit.Domain.Import;
using Cockpit.Domain.Livraisons;
using Cockpit.Domain.Projets;

namespace Cockpit.Application.Tests.Import;

/// <summary>Initialisation des devis et des PV depuis le fichier de suivi (décision A53) : projets créés, devis, PV liés, annulation.</summary>
public sealed class InitialisationSuiviTests : IDisposable
{
    private readonly Banc _banc = new();

    public void Dispose() => _banc.Dispose();

    private sealed class Classeur(params Tableau[] feuilles) : ILecteurClasseur
    {
        public IReadOnlyList<Tableau> LireFeuilles(byte[] octets) =>
            octets.Length == 0 ? throw new InvalidDataException("illisible") : feuilles;
    }

    private static readonly string[] EnteteDevis = ["ID", "Organisation", "Référence", "Référent", "Commentaires", "Montant (HT)", "Nombre de tranches", "Statut", "N° facture 1"];
    private static readonly string[] EntetePv = ["Chrono PV", "Client", "Date de livraison", "Date de signature", "Fin de VABF / Fin de VSR", "Statut", "Email"];

    private static Classeur Fichier() => new(
        new Tableau(EnteteDevis, [
            ["3039", "ACF - PIFi - Lot 2.2 2026", "CO-2026-3039", "Moi", "BDC reçu", "6125", "", "En cours", ""],
            ["3036", "FAGI - Mise à jour du formulaire externe", "CO-2026-3036", "Moi", "", "5726", "", "Cloturé", "F-2026-11-227"],
            ["3046", "Autre client - Enveloppe", "CO-2026-3046", "Moi", "", "100", "", "En cours", ""]]),
        new Tableau(EntetePv, [
            ["PV-2026-050", "FAGI", "2026-11-12", "", "Livraison PROD Evol - CO-2026-3036", "Signé", "Laura <laura@fagi.org>, perso@gmail.com"],
            ["PV-2026-018", "ACF", "2026-04-09", "", "Livraison LOT 1 Evols - PIFI", "Envoyé", "contact@acf.org"],
            ["PV-2026-060", "ACF", "2026-11-20", "", "Livraison sprint 3 AMS", "A envoyer", "contact@acf.org; leopold@cabinet-conseil.example"]]));

    private ServiceInitialisationSuivi Service(ILecteurClasseur l) => new(_banc.Base.Entrepot, l, _banc.Base.Horloge, _banc.Bus);

    private static readonly byte[] Octets = [1];
    private static readonly DateOnly Depuis = new(2024, 8, 1);

    [Fact]
    public void Montre_ce_qui_sera_repris_et_les_projets_a_creer_sans_rien_ecrire()
    {
        var apercu = Service(Fichier()).Analyser("suivi.xlsx", Octets, Depuis);

        Assert.Equal((2, 3), (apercu.Devis, apercu.Pv));
        Assert.Contains(apercu.Projets, p => p is { Projet: "FAGI", ACreer: true, Devis: 1, Pv: 1 });
        Assert.Contains("à créer", apercu.Message);
        Assert.Equal(1, apercu.AutresClients);
        Assert.Empty(_banc.Base.Entrepot.Lister<Avenant>());
    }

    [Fact]
    public void Cree_les_projets_manquants_les_devis_et_les_pv_lies_a_leur_devis()
    {
        var service = Service(Fichier());
        service.Analyser("suivi.xlsx", Octets, Depuis);

        var resultat = service.Appliquer(Depuis);

        Assert.Equal((2, 3, 2), (resultat.Devis, resultat.Pv, resultat.ProjetsCrees));
        var fagi = _banc.Base.Entrepot.Lister<Projet>().Single(p => p.Nom == "FAGI");
        var acf = _banc.Base.Entrepot.Lister<Projet>().Single(p => p.Nom == "ACF");
        Assert.Equal(["AMS", "PIFI"], acf.Modules);
        Assert.Contains(_banc.Base.Entrepot.Lister<Client>(), c => c.Nom == "Action contre la Faim");

        var devis = Assert.Single(_banc.Base.Entrepot.ListerParProjet<Avenant>(fagi.Id));
        Assert.Equal((NatureAvenant.Devis, "CO-2026-3036", 5726m, true), (devis.Nature, devis.Numero, devis.MontantEuros, devis.Signe));
        var jalon = Assert.Single(_banc.Base.Entrepot.ListerParProjet<Jalon>(fagi.Id));
        Assert.Equal((devis.Id, "PV-2026-050", TypePv.Mep), (jalon.DevisId, jalon.PvNumero, Livrables.TypeDePv(jalon)));
        Assert.Equal(new DateOnly(2026, 11, 12), jalon.PvSigneLe);
        Assert.Equal(new DateOnly(2026, 11, 12), jalon.FacturationDemandeeLe);   // devis clôturé et facturé : pas de rappel
    }

    [Fact]
    public void Les_pv_en_cours_declenchent_les_bons_rappels()
    {
        var service = Service(Fichier());
        service.Analyser("suivi.xlsx", Octets, Depuis);
        service.Appliquer(Depuis);
        var jalons = _banc.Base.Entrepot.Lister<Projet>().SelectMany(p => _banc.Base.Entrepot.ListerParProjet<Jalon>(p.Id)).ToDictionary(j => j.PvNumero!);

        var aujourdhui = new DateOnly(2026, 12, 2);
        Assert.Equal(EtatLivraison.Terminee, Livrables.Etat(jalons["PV-2026-050"], aujourdhui));
        Assert.Equal(EtatLivraison.PvAttendu, Livrables.Etat(jalons["PV-2026-018"], aujourdhui));
        Assert.Equal(EtatLivraison.PvAEmettre, Livrables.Etat(jalons["PV-2026-060"], aujourdhui));
        Assert.Equal("AMS", jalons["PV-2026-060"].Module);
    }

    [Fact]
    public void Se_rattache_a_un_projet_existant_au_lieu_d_en_creer_un_autre_et_ne_reprend_rien_deux_fois()
    {
        var client = new Client { Nom = "Action contre la Faim" };
        var projet = new Projet { Nom = "ACF", ClientId = client.Id };
        _banc.Base.Entrepot.Enregistrer(client);
        _banc.Base.Entrepot.Enregistrer(projet);
        var service = Service(Fichier());
        service.Analyser("suivi.xlsx", Octets, Depuis);
        service.Appliquer(Depuis);

        Assert.Single(_banc.Base.Entrepot.Lister<Projet>(), p => p.Nom == "ACF");
        Assert.Single(_banc.Base.Entrepot.ListerParProjet<Avenant>(projet.Id));

        var second = service.Analyser("suivi.xlsx", Octets, Depuis);
        Assert.Equal((0, 0), (second.Devis, second.Pv));
        Assert.Equal(5, second.DejaPresents);
    }

    [Fact]
    public void Annule_toute_l_initialisation_projets_compris()
    {
        var service = Service(Fichier());
        service.Analyser("suivi.xlsx", Octets, Depuis);
        service.Appliquer(Depuis);

        var annule = service.AnnulerDerniere();

        Assert.Contains("annulée", annule.Message);
        Assert.Empty(_banc.Base.Entrepot.Lister<Avenant>());
        Assert.DoesNotContain(_banc.Base.Entrepot.Lister<Projet>(), p => p.Nom is "ACF" or "FAGI");
        Assert.Equal("Aucune initialisation à annuler.", service.AnnulerDerniere().Message);
    }

    [Fact]
    public void Explique_un_fichier_illisible_ou_qui_n_est_pas_le_bon()
    {
        var illisible = Assert.Throws<InvalidOperationException>(() => Service(new Classeur()).Analyser("x.xlsx", [], Depuis));
        Assert.Contains("n'a pas pu être lu", illisible.Message);

        var autre = new Classeur(new Tableau(["Client", "Nb de licences"], []));
        var mauvais = Assert.Throws<InvalidOperationException>(() => Service(autre).Analyser("x.xlsx", Octets, Depuis));
        Assert.Contains("n'est pas le fichier de suivi attendu", mauvais.Message);
        Assert.Contains("Choisir le bon fichier", mauvais.Message);

        Assert.Throws<InvalidOperationException>(() => Service(Fichier()).Appliquer(Depuis));
    }

    [Fact]
    public void Apprend_les_domaines_des_clients_depuis_la_colonne_email_sans_messageries_publiques_ni_le_votre()
    {
        var service = Service(Fichier());
        var apercu = service.Analyser("suivi.xlsx", Octets, Depuis);
        Assert.Equal(2, apercu.Domaines);
        Assert.Contains("2 domaines de messagerie seront appris", apercu.Message);

        service.Appliquer(Depuis);

        var clients = _banc.Base.Entrepot.Lister<Client>().ToDictionary(c => c.Nom);
        Assert.Equal(["fagi.org"], clients["FAGI"].Domaines);
        Assert.Equal(["acf.org"], clients["Action contre la Faim"].Domaines);
    }

    [Fact]
    public void N_apprend_aucun_domaine_tant_que_vos_adresses_ne_sont_pas_renseignees()
    {
        _banc.Base.Entrepot.Enregistrer(_banc.Base.Entrepot.Lire<Profil>(Profil.IdUnique)! with { Adresses = [] });
        var service = Service(Fichier());

        var apercu = service.Analyser("suivi.xlsx", Octets, Depuis);
        service.Appliquer(Depuis);

        Assert.Equal(0, apercu.Domaines);
        Assert.Contains("vos adresses ne sont pas renseignées", apercu.Message);
        Assert.All(_banc.Base.Entrepot.Lister<Client>().Where(c => c.Nom is "FAGI" or "Action contre la Faim"), c => Assert.Empty(c.Domaines));
    }
}
