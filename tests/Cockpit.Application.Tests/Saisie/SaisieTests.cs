using Cockpit.Application.Evenements;
using Cockpit.Application.Saisie;
using Cockpit.Application.TableauDeBord;
using Cockpit.Domain.Calendrier;
using Cockpit.Domain.Import;
using Cockpit.Domain.Projets;
using Cockpit.Infrastructure.Tests.Outils;

namespace Cockpit.Application.Tests.Saisie;

/// <summary>Écrans de saisie : validation, jour non ouvré (CDC §16), suppression récupérable, vues.</summary>
public sealed class SaisieTests : IDisposable
{
    private readonly BaseTemporaire _b = new();
    private readonly ServiceSaisie _saisie;
    private readonly ServiceVues _vues;
    private readonly List<EvenementCockpit> _evenements = [];
    private static DateOnly J(string iso) => DateOnly.Parse(iso);

    public SaisieTests()
    {
        var bus = new BusEvenements();
        bus.Abonner(_evenements.Add);
        _saisie = new ServiceSaisie(_b.Entrepot, _b.Horloge, bus);
        var tableau = new ServiceTableauDeBord(_b.Entrepot, _b.Horloge, () => FournisseurCalendrier.Construire(_b.Entrepot));
        _vues = new ServiceVues(_b.Entrepot, _b.Horloge, tableau);
    }

    public void Dispose() => _b.Dispose();

    private Guid Client(string nom = "Cordier Logistique") =>
        Guid.Parse(_saisie.EnregistrerClient(new SaisieClient(null, nom, ["cordier-logistique.example"], 3, 3)).Id!);

    private Guid Projet(string nom = "Portail Fournisseurs", Guid? client = null) =>
        Guid.Parse(_saisie.EnregistrerProjet(new SaisieProjet(null, nom, client ?? Client(), "Libre", "actif", 120, ["DC-07"], null, 85, 100, 5, true)).Id!);

    // ---------- Projets et clients ----------

    [Fact]
    public void Cree_puis_modifie_un_projet()
    {
        var client = Client();
        var creation = _saisie.EnregistrerProjet(new SaisieProjet(null, "  Portail Fournisseurs ", client, "Libre", "actif", 120, ["DC-07", " ", "dc-07"], "https://claude.ai/project/abc", 80, 110, 4, false));
        var id = Guid.Parse(creation.Id!);

        Assert.Equal("Projet « Portail Fournisseurs » créé.", creation.Message);
        var projet = _b.Entrepot.Lire<Projet>(id)!;
        Assert.Equal(["DC-07"], projet.MotsCles);
        Assert.Equal(0.80m, projet.Seuils.BudgetAlerte);
        Assert.False(projet.Seuils.TachesEnRetard);

        var modification = _saisie.EnregistrerProjet(new SaisieProjet(id, "Portail Fournisseurs v2", client, "Libre", "termine", 140, [], null, 85, 100, 5, true));
        Assert.Equal("Projet « Portail Fournisseurs v2 » enregistré.", modification.Message);
        Assert.Equal(StatutProjet.Termine, _b.Entrepot.Lire<Projet>(id)!.Statut);
        Assert.Contains(_evenements, e => e is DonneesProjetModifiees m && m.ProjetId == id);
    }

    [Theory]
    [InlineData("", "nom", "Le nom du projet est vide.")]
    [InlineData("Existant", "nom", "Un projet s'appelle déjà « Existant ». Choisir un autre nom.")]
    public void Refuse_un_nom_de_projet_vide_ou_deja_pris(string nom, string champ, string debut)
    {
        var client = Client();
        Projet("Existant", client);

        var erreur = Assert.Throws<SaisieInvalideException>(() =>
            _saisie.EnregistrerProjet(new SaisieProjet(null, nom, client, "Libre", "actif", 0, [], null, 85, 100, 5, true)));

        Assert.Equal(champ, erreur.Champ);
        Assert.StartsWith(debut, erreur.Message);
    }

    [Theory]
    [InlineData("Kanban", 85, 100, "methode", "La méthode « Kanban » arrive en phase 2. Choisir « Libre » pour l'instant.")]
    [InlineData("Libre", 100, 90, "seuilCritique", "Le seuil critique doit être supérieur au seuil d'alerte (par défaut 85 % et 100 %).")]
    public void Explique_les_reglages_de_projet_refuses(string methode, int alerte, int critique, string champ, string message)
    {
        var erreur = Assert.Throws<SaisieInvalideException>(() =>
            _saisie.EnregistrerProjet(new SaisieProjet(null, "Nouveau", Client(), methode, "actif", 0, [], null, alerte, critique, 5, true)));

        Assert.Equal(champ, erreur.Champ);
        Assert.Equal(message, erreur.Message);
    }

    [Fact]
    public void Refuse_un_lien_Claude_qui_n_est_pas_une_adresse_https()
    {
        var erreur = Assert.Throws<SaisieInvalideException>(() =>
            _saisie.EnregistrerProjet(new SaisieProjet(null, "Nouveau", Client(), "Libre", "actif", 0, [], "claude.ai/projet", 85, 100, 5, true)));

        Assert.Equal("lienClaude", erreur.Champ);
    }

    [Fact]
    public void Nettoie_les_domaines_du_client_et_refuse_un_domaine_invalide()
    {
        var id = Guid.Parse(_saisie.EnregistrerClient(new SaisieClient(null, "Maison Verdier", ["@Maison-Verdier.example", "julien@maison-verdier.example", "verdier.example"], 4, 2)).Id!);

        Assert.Equal(["maison-verdier.example", "verdier.example"], _b.Entrepot.Lire<Client>(id)!.Domaines);

        var erreur = Assert.Throws<SaisieInvalideException>(() => _saisie.EnregistrerClient(new SaisieClient(null, "Autre", ["pas un domaine"], 3, 3)));
        Assert.Equal("domaines", erreur.Champ);
    }

    [Fact]
    public void Refuse_de_supprimer_un_client_qui_a_des_projets()
    {
        var client = Client();
        Projet(client: client);

        var erreur = Assert.Throws<SaisieInvalideException>(() => _saisie.Supprimer("client", client));

        Assert.Equal("« Cordier Logistique » a 1 projet. Rattacher ces projets à un autre client avant de supprimer celui-ci.", erreur.Message);
    }

    // ---------- Jours non ouvrés (CDC §16) ----------

    [Fact]
    public void Propose_de_ramener_un_jalon_pose_un_jour_ferie()
    {
        var projet = Projet();

        var resultat = _saisie.EnregistrerJalon(new SaisieJalon(null, projet, "Livraison lot 3", J("2026-12-25"), "livraison", false, false));

        Assert.False(resultat.Enregistre);
        Assert.Equal("Le vendredi 25/12 n'est pas un jour ouvré (jour férié : Noël). Ramener l'échéance au jeudi 24/12 ?", resultat.Avertissement);
        Assert.Equal("2026-12-24", resultat.DateProposee);
        Assert.Empty(_b.Entrepot.Lister<Jalon>());

        var garde = _saisie.EnregistrerJalon(new SaisieJalon(null, projet, "Livraison lot 3", J("2026-12-25"), "livraison", false, true));
        Assert.True(garde.Enregistre);
        Assert.Equal("MEP « Livraison lot 3 » enregistrée au vendredi 25/12.", garde.Message);
    }

    [Fact]
    public void Tient_compte_des_conges_saisis_pour_les_jours_non_ouvres()
    {
        _saisie.EnregistrerAbsence(new SaisieAbsence(null, J("2026-12-21"), J("2026-12-24"), "conge", false, false));

        var resultat = _saisie.EnregistrerTache(new SaisieTache(null, null, "Préparer le bilan", J("2026-12-22"), "normale", false, false));

        Assert.Equal("Le mardi 22/12 n'est pas un jour ouvré (congé). Ramener l'échéance au vendredi 18/12 ?", resultat.Avertissement);
    }

    [Fact]
    public void Applique_les_options_du_calendrier_saisies_dans_les_reglages()
    {
        _saisie.EnregistrerReglages(new SaisieReglages("Léopold", ["leopold@cabinet-conseil.example"], LundiPentecoteTravaille: true, FeriesAlsaceMoselle: false));

        Assert.True(FournisseurCalendrier.Construire(_b.Entrepot).EstOuvre(J("2026-05-25")));
    }

    // ---------- Budget, tâches, absences ----------

    [Fact]
    public void Enregistre_un_lot_d_evolutions_date_du_jour()
    {
        var projet = Projet();

        var resultat = _saisie.EnregistrerLot(new SaisieLot(null, projet, "Lot d'évolutions 12", 15, 9, 4));

        Assert.Equal("« Lot d'évolutions 12 » enregistré : 9 j consommés sur 15 j.", resultat.Message);
        Assert.Equal(J("2026-12-01"), Assert.Single(_b.Entrepot.Lister<LigneBudgetaire>()).MajLe);
        Assert.Throws<SaisieInvalideException>(() => _saisie.EnregistrerLot(new SaisieLot(null, projet, "lot d'evolutions 12", 1, 0, 0)));
        Assert.Throws<SaisieInvalideException>(() => _saisie.EnregistrerLot(new SaisieLot(null, projet, "Autre", -1, 0, 0)));
    }

    [Fact]
    public void Suit_l_etape_d_un_lot_d_evolutions_du_souhait_au_devis_signe()
    {
        var projet = Projet();

        var lot = Guid.Parse(_saisie.EnregistrerLot(new SaisieLot(null, projet, "Lot RSF 2027-1", 0, 0, 0, Etape: "souhaits")).Id!);
        Assert.Equal(EtapeLot.SouhaitsRegroupes, _b.Entrepot.Lire<LigneBudgetaire>(lot)!.Etape);

        _saisie.EnregistrerLot(new SaisieLot(lot, projet, "Lot RSF 2027-1", 12, 0, 12, Etape: "validation"));
        Assert.Equal(EtapeLot.EstimationAValider, _b.Entrepot.Lire<LigneBudgetaire>(lot)!.Etape);

        _saisie.EnregistrerLot(new SaisieLot(lot, projet, "Lot RSF 2027-1", 12, 0, 12));   // sans étape : elle ne change pas
        Assert.Equal(EtapeLot.EstimationAValider, _b.Entrepot.Lire<LigneBudgetaire>(lot)!.Etape);

        Assert.Equal("validation", _vues.Fiche(projet).Lots.Single().Etape);
        var erreur = Assert.Throws<SaisieInvalideException>(() => _saisie.EnregistrerLot(new SaisieLot(lot, projet, "Lot RSF 2027-1", 12, 0, 12, Etape: "autre")));
        Assert.Equal("etape", erreur.Champ);
    }

    [Fact]
    public void Ouvre_une_attente_client_quand_l_estimation_ou_le_devis_part_chez_le_client_et_la_ferme_ensuite()
    {
        var projet = Projet();
        var lot = Guid.Parse(_saisie.EnregistrerLot(new SaisieLot(null, projet, "Lot RSF 2027-1", 0, 0, 0, Etape: "estimation")).Id!);
        Assert.Empty(_b.Entrepot.Lister<Attente>());   // estimation interne : rien n'attend le client

        var message = _saisie.EnregistrerLot(new SaisieLot(lot, projet, "Lot RSF 2027-1", 10, 0, 10, Etape: "validation")).Message;
        var attente = Assert.Single(_b.Entrepot.Lister<Attente>());
        Assert.Contains("Une attente client est ouverte", message, StringComparison.Ordinal);
        Assert.Equal("Validation de l'estimation du lot « Lot RSF 2027-1 »", attente.Attendu);
        Assert.Equal(lot, attente.LotId);
        Assert.False(attente.Close);

        _saisie.EnregistrerLot(new SaisieLot(lot, projet, "Lot RSF 2027-1", 10, 0, 10, Etape: "validation"));   // même étape : pas de doublon
        Assert.Single(_b.Entrepot.Lister<Attente>());

        _saisie.EnregistrerLot(new SaisieLot(lot, projet, "Lot RSF 2027-1", 10, 0, 10, Etape: "devis"));
        var toutes = _b.Entrepot.Lister<Attente>();
        Assert.True(toutes.Single(a => a.Attendu.StartsWith("Validation", StringComparison.Ordinal)).Close);
        Assert.False(toutes.Single(a => a.Attendu.StartsWith("Signature", StringComparison.Ordinal)).Close);

        _saisie.EnregistrerLot(new SaisieLot(lot, projet, "Lot RSF 2027-1", 10, 0, 10, Etape: "signe"));
        Assert.All(_b.Entrepot.Lister<Attente>(), a => Assert.True(a.Close));
    }

    [Fact]
    public void Compte_les_tickets_ouverts_d_un_lot_par_son_etiquette()
    {
        var projet = Projet();
        _saisie.EnregistrerLot(new SaisieLot(null, projet, "Lot RSF 2027-1", 10, 0, 10, Etape: "estimation", Etiquette: "RSF_2027-1"));
        foreach (var (titre, faite, etiquette) in new[] { ("A", false, "rsf_2027-1"), ("B", false, "AUTRE"), ("C", true, "RSF_2027-1"), ("D", false, "RSF_2027-1") })
        {
            _b.Entrepot.Enregistrer(new Tache { ProjetId = projet, Titre = titre, Faite = faite, Etiquettes = [etiquette] });
        }

        var lot = Assert.Single(_vues.Fiche(projet).Lots);

        Assert.Equal("RSF_2027-1", lot.Etiquette);
        Assert.Equal(2, lot.TicketsOuverts);   // A et D : B a une autre étiquette, C est faite
    }

    [Fact]
    public void Precise_si_un_avenant_compte_dans_le_budget()
    {
        var projet = Projet();

        Assert.Equal("Avenant « DC-07 » (12 j) enregistré, non signé : pas encore compté dans le budget prévu.",
            _saisie.EnregistrerAvenant(new SaisieAvenant(null, projet, "DC-07", 12, false)).Message);
    }

    [Fact]
    public void Distingue_un_devis_d_un_avenant()
    {
        var projet = Projet();

        var devis = _saisie.EnregistrerAvenant(new SaisieAvenant(null, projet, "Évolutions 2027 – suivi des formations", 8, true, "devis"));

        Assert.Equal("Devis « Évolutions 2027 – suivi des formations » (8 j) enregistré, compté dans le budget prévu.", devis.Message);
        Assert.Equal("devis", Assert.Single(_vues.Fiche(projet).Avenants).Nature);
        Assert.Equal("Devis « Évolutions 2027 – suivi des formations » supprimé.", _saisie.Supprimer("avenant", Guid.Parse(devis.Id!)).Message);
        Assert.Throws<SaisieInvalideException>(() => _saisie.EnregistrerAvenant(new SaisieAvenant(null, projet, "X", 1, false, "bon de commande")));
    }

    [Fact]
    public void Cree_une_tache_puis_la_coche()
    {
        var projet = Projet();
        var id = Guid.Parse(_saisie.EnregistrerTache(new SaisieTache(null, projet, "Chiffrer DC-07", J("2026-12-03"), "haute", false, false)).Id!);

        _saisie.EnregistrerTache(new SaisieTache(id, projet, "Chiffrer DC-07", J("2026-12-03"), "haute", true, false));

        var tache = _b.Entrepot.Lire<Tache>(id)!;
        Assert.True(tache.Faite);
        Assert.Equal(J("2026-12-01"), tache.FaiteLe);
        Assert.Equal(Priorite.Haute, tache.Priorite);
    }

    [Fact]
    public void Compte_les_jours_ouvres_d_un_conge_et_refuse_une_periode_inversee()
    {
        var resultat = _saisie.EnregistrerAbsence(new SaisieAbsence(null, J("2026-12-21"), J("2026-12-31"), "conge", false, true));

        Assert.Equal("Congé du lundi 21/12 au jeudi 31/12 enregistré : 7,5 jours ouvrés d'absence.", resultat.Message);
        var erreur = Assert.Throws<SaisieInvalideException>(() => _saisie.EnregistrerAbsence(new SaisieAbsence(null, J("2026-12-31"), J("2026-12-21"), "conge", false, false)));
        Assert.Equal("fin", erreur.Champ);
    }

    [Fact]
    public void Refuse_une_adresse_incomplete_dans_les_reglages()
    {
        var erreur = Assert.Throws<SaisieInvalideException>(() => _saisie.EnregistrerReglages(new SaisieReglages("Léopold", ["leopold@"], false, false)));

        Assert.Equal("adresses", erreur.Champ);
    }

    // ---------- Suppression récupérable ----------

    [Fact]
    public void Supprime_un_jalon_puis_annule_la_suppression()
    {
        var projet = Projet();
        var id = Guid.Parse(_saisie.EnregistrerJalon(new SaisieJalon(null, projet, "Comité", J("2026-12-10"), "jalon", false, false)).Id!);

        Assert.Equal("« Comité » supprimé.", _saisie.Supprimer("jalon", id).Message);
        Assert.Empty(_b.Entrepot.Lister<Jalon>());

        _saisie.Restaurer("jalon", id);
        Assert.Single(_b.Entrepot.Lister<Jalon>());
    }

    // ---------- Vues ----------

    [Fact]
    public void Construit_la_fiche_projet_complete()
    {
        var projet = Projet();
        _saisie.EnregistrerJalon(new SaisieJalon(null, projet, "Livraison lot 3", J("2026-12-11"), "livraison", false, false));
        _saisie.EnregistrerLot(new SaisieLot(null, projet, "Lot d'évolutions 12", 15, 9, 4));
        _saisie.EnregistrerAvenant(new SaisieAvenant(null, projet, "DC-07", 12, true));
        _b.Entrepot.Enregistrer(new Tache { ProjetId = projet, Titre = "Filtre", ReferenceExterne = "SUP-15", StatutExterne = "To Do" });

        var fiche = _vues.Fiche(projet);

        Assert.Equal("Portail Fournisseurs", fiche.Nom);
        Assert.Equal(new SeuilsVue(85, 100, 5, true), fiche.Seuils);
        Assert.Equal("livraison", Assert.Single(fiche.Jalons).Type);
        Assert.Equal("2026-12-01", Assert.Single(fiche.Lots).MajLe);
        Assert.True(Assert.Single(fiche.Avenants).Signe);
        Assert.Equal("SUP-15", Assert.Single(fiche.Taches).Reference);
        Assert.Equal(132m, fiche.Resume.Budget.Prevu);
        Assert.Equal("2026-12-11", fiche.Resume.ProchaineEcheance?.Date);
    }

    [Fact]
    public void Garde_la_fiche_d_un_projet_termine_consultable()
    {
        var client = Client();
        var id = Guid.Parse(_saisie.EnregistrerProjet(new SaisieProjet(null, "Ancien", client, "Libre", "termine", 10, [], null, 85, 100, 5, true)).Id!);

        Assert.Equal("termine", _vues.Fiche(id).Statut);
    }

    [Fact]
    public void Construit_les_reglages_et_les_methodes_disponibles()
    {
        var projet = Projet();
        _b.Entrepot.Enregistrer(new RegleClassement(Guid.NewGuid(), TypeCondition.Expediteur, "helene.brun@cordier-logistique.example", projet));
        _b.Entrepot.Enregistrer(new Domain.Import.Import { Date = BaseTemporaire.T0.AddDays(-2), NomFichier = "dc07.eml", EmpreinteOriginal = "sha256:x", Nouveaux = 1 });
        _b.Entrepot.Enregistrer(new Domain.Import.Import { Date = BaseTemporaire.T0.AddDays(-40), NomFichier = "ancien.eml", EmpreinteOriginal = "sha256:y", Nouveaux = 2, Doublons = 1 });
        _saisie.EnregistrerAbsence(new SaisieAbsence(null, J("2026-12-24"), J("2026-12-24"), "rtt", true, false));

        var r = _vues.Referentiel();

        Assert.Equal("Expéditeur helene.brun@cordier-logistique.example → « Portail Fournisseurs »", Assert.Single(r.Regles).Libelle);
        Assert.Equal([true, false], r.Imports.Select(i => i.Annulable));
        Assert.Equal("2 nouveaux, 1 doublon", r.Imports[1].CompteRendu);
        Assert.Equal(1, Assert.Single(r.Clients).Projets);
        Assert.Equal("RTT le 24/12 après-midi (0,5 jour ouvré)", Assert.Single(r.Reglages.Absences).Libelle);
        Assert.Equal(["Libre"], r.Methodes.Where(m => m.Disponible).Select(m => m.Nom));
        Assert.Equal("Disponible en phase 2", r.Methodes.Single(m => m.Nom == "Kanban").Precision);
    }

    [Fact]
    public void Cherche_dans_les_echanges_classes()
    {
        var projet = Projet();
        var echange = new Echange
        {
            ProjetId = projet, Type = TypeEchange.Mail, Objet = "Demande de changement DC-07", Texte = "Gestion des acomptes à chiffrer",
            Empreinte = "mid:x", FilId = Guid.NewGuid(), ImportId = Guid.NewGuid(), EmpreinteOriginal = "sha256:x", Date = BaseTemporaire.T0,
        };
        _b.Entrepot.Enregistrer(echange);
        _b.Entrepot.IndexerTexte("echange", echange.Id, $"{echange.Objet}\n{echange.Texte}");

        var resultat = Assert.Single(_vues.Rechercher("acompte"));

        Assert.Equal("Portail Fournisseurs", resultat.Projet);
        Assert.Equal("Demande de changement DC-07", resultat.Titre);
        Assert.Contains("[acomptes]", resultat.Extrait);
        Assert.Empty(_vues.Rechercher("inexistant"));
    }

    // ---------- Modules et mode (décision A32) ----------

    private Guid ProjetAcf()
    {
        var client = Guid.Parse(_saisie.EnregistrerClient(new SaisieClient(null, "Action contre la Faim", ["actioncontrelafaim.org"], 5, 3)).Id!);
        return Guid.Parse(_saisie.EnregistrerProjet(new SaisieProjet(null, "ACF", client, "Libre", "actif", 0, [], null, 85, 100, 5, true, "run", ["AMS", " PIFI ", "ams"])).Id!);
    }

    [Fact]
    public void Enregistre_le_mode_et_les_modules_du_projet()
    {
        var id = ProjetAcf();

        var projet = _b.Entrepot.Lire<Projet>(id)!;
        Assert.Equal(ModeProjet.Run, projet.Mode);
        Assert.Equal(["AMS", "PIFI"], projet.Modules);
        var fiche = _vues.Fiche(id);
        Assert.Equal("run", fiche.Mode);
        Assert.Equal(["AMS", "PIFI"], fiche.Resume.Modules);
    }

    [Fact]
    public void Rattache_jalons_lots_et_taches_a_un_module_du_projet()
    {
        var id = ProjetAcf();

        _saisie.EnregistrerJalon(new SaisieJalon(null, id, "MEP PIFI 4.12", J("2026-12-10"), "livraison", false, false, "pifi"));
        _saisie.EnregistrerLot(new SaisieLot(null, id, "Lot d'évolutions AMS T1", 20, 5, 15, "AMS"));
        _saisie.EnregistrerTache(new SaisieTache(null, id, "Recette des engagements", J("2026-12-08"), "normale", false, false, "PIFI"));

        var fiche = _vues.Fiche(id);
        Assert.Equal("PIFI", Assert.Single(fiche.Jalons).Module);
        Assert.Equal("AMS", Assert.Single(fiche.Lots).Module);
        Assert.Equal("PIFI", Assert.Single(fiche.Taches).Module);
    }

    [Fact]
    public void Refuse_un_module_inconnu_du_projet()
    {
        var id = ProjetAcf();

        var erreur = Assert.Throws<SaisieInvalideException>(() =>
            _saisie.EnregistrerTache(new SaisieTache(null, id, "Tâche", null, "normale", false, false, "Impact")));

        Assert.Equal("module", erreur.Champ);
        Assert.Equal("Le module « Impact » n'existe pas dans « ACF ». Choisir un module de la liste, ou l'ajouter dans « Modifier le projet ».", erreur.Message);
    }

    [Fact]
    public void Refuse_de_retirer_un_module_encore_utilise()
    {
        var id = ProjetAcf();
        var projet = _b.Entrepot.Lire<Projet>(id)!;
        _saisie.EnregistrerTache(new SaisieTache(null, id, "Recette PIFI", null, "normale", false, false, "PIFI"));

        var erreur = Assert.Throws<SaisieInvalideException>(() => _saisie.EnregistrerProjet(
            new SaisieProjet(id, "ACF", projet.ClientId, "Libre", "actif", 0, [], null, 85, 100, 5, true, "run", ["AMS"])));

        Assert.Equal("Le module « PIFI » est utilisé par 1 élément (jalons, lots, tâches). Les rattacher à un autre module avant de le retirer.", erreur.Message);
    }

    [Fact]
    public void Refuse_un_mode_inconnu()
    {
        var erreur = Assert.Throws<SaisieInvalideException>(() => _saisie.EnregistrerProjet(
            new SaisieProjet(null, "X", Client(), "Libre", "actif", 0, [], null, 85, 100, 5, true, "tma", [])));

        Assert.Equal("mode", erreur.Champ);
    }
}
