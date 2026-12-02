using System.Text;
using Cockpit.Application.Evenements;
using Cockpit.Application.Import;
using Cockpit.Domain.Import;
using Cockpit.Domain.Projets;

namespace Cockpit.Application.Tests.Import;

/// <summary>
/// Import et boîte d'entrée de bout en bout (CDC §3, §7, §15) : dédoublonnage, classement, validation,
/// règles apprises, attentes, annulations.
/// </summary>
public sealed class BoiteEntreeTests : IDisposable
{
    private readonly Banc _banc = new();

    public void Dispose() => _banc.Dispose();

    private static readonly string Dc07 = Banc.Mail("dc07@cordier-logistique.example", "Hélène Brun <helene.brun@cordier-logistique.example>", Banc.Moi,
        "TR: Demande de changement DC-07", "Nous souhaitons ajouter la gestion des acomptes. Pouvez-vous chiffrer avant le 03/12 ?");

    [Fact]
    public async Task Importe_un_mail_et_propose_le_projet_du_client_avec_une_tache()
    {
        var compteRendu = await _banc.ImporterEml("dc07.eml", Dc07);

        Assert.Equal("1 nouveau, 0 doublon", compteRendu.Message);
        var element = Assert.Single(_banc.Boite.AValider());
        Assert.Equal(_banc.Portail.Id, element.Proposition.ProjetId);
        Assert.Equal(Sens.Recu, element.Sens);
        var tache = Assert.Single(element.Actions, a => a.Type == TypeAction.CreerTache);
        Assert.Equal(new DateOnly(2026, 12, 3), tache.Echeance);
        Assert.Contains(_banc.Recus, e => e is ImportTermine { Nouveaux: 1, Doublons: 0 });
        Assert.True(_banc.Base.Coffre.Contient(element.EmpreinteOriginal));
    }

    [Fact]
    public async Task Ne_cree_jamais_deux_fois_le_meme_mail()
    {
        await _banc.ImporterEml("dc07.eml", Dc07);

        var second = await _banc.ImporterEml("dc07-copie.eml", Dc07);

        Assert.Equal("0 nouveau, 1 doublon", second.Message);
        Assert.Single(_banc.Boite.AValider());
    }

    [Fact]
    public async Task Valide_un_element_en_creant_l_echange_et_les_taches()
    {
        await _banc.ImporterEml("dc07.eml", Dc07);
        var element = _banc.Boite.AValider()[0];

        var resultat = _banc.Boite.Valider(element.Id, _banc.Portail.Id);

        Assert.Equal("Classé dans Portail Fournisseurs · 1 action ajoutée.", resultat.Message);
        Assert.Null(resultat.RegleCreee);
        Assert.Empty(_banc.Boite.AValider());
        var echange = Assert.Single(_banc.Base.Entrepot.ListerParProjet<Echange>(_banc.Portail.Id));
        Assert.Equal("helene.brun@cordier-logistique.example", echange.Expediteur?.Email);
        var tache = Assert.Single(_banc.Base.Entrepot.ListerParProjet<Tache>(_banc.Portail.Id));
        Assert.Equal(echange.Id, tache.EchangeSourceId);
        Assert.Single(_banc.Base.Base.Recherche.Chercher("acomptes"));
    }

    [Fact]
    public async Task Apprend_une_regle_quand_l_utilisateur_corrige_le_projet()
    {
        await _banc.ImporterEml("dc07.eml", Dc07);

        var resultat = _banc.Boite.Valider(_banc.Boite.AValider()[0].Id, _banc.Commandes.Id);

        Assert.Equal("Règle créée : helene.brun@cordier-logistique.example sera proposé pour « Gestion des commandes ». Vous pourrez la modifier.", resultat.RegleCreee);
        var suivant = Banc.Mail("autre@cordier-logistique.example", "helene.brun@cordier-logistique.example", Banc.Moi, "Nouveau sujet", "Bonjour.");
        await _banc.ImporterEml("autre.eml", suivant);
        var propose = _banc.Boite.AValider()[0].Proposition;
        Assert.Equal(_banc.Commandes.Id, propose.ProjetId);
        Assert.Equal(OrigineProposition.Regle, propose.Origine);
    }

    [Fact]
    public async Task Propose_le_projet_du_fil_pour_une_reponse()
    {
        await _banc.ImporterEml("dc07.eml", Dc07);
        _banc.Boite.Valider(_banc.Boite.AValider()[0].Id, _banc.Commandes.Id);
        var reponse = Banc.Mail("dc07-suite@x.example", "inconnu@ailleurs.example", Banc.Moi, "RE: Demande de changement DC-07", "Voici le détail.",
            inReplyTo: "dc07@cordier-logistique.example");

        await _banc.ImporterEml("suite.eml", reponse);

        var proposition = _banc.Boite.AValider()[0].Proposition;
        Assert.Equal(_banc.Commandes.Id, proposition.ProjetId);
        Assert.Equal(OrigineProposition.Fil, proposition.Origine);
    }

    [Fact]
    public async Task Ouvre_une_attente_pour_une_demande_envoyee_puis_la_clot_a_la_reponse_du_client()
    {
        var envoye = Banc.Mail("demande-lot3@cabinet-conseil.example", Banc.Moi, "julien.fabre@maison-verdier.example",
            "Validation de la recette", "Merci de confirmer avant le 07/12 la date de retest.");
        await _banc.ImporterEml("envoye.eml", envoye);
        var element = _banc.Boite.AValider()[0];
        Assert.Equal(Sens.Envoye, element.Sens);
        Assert.True(element.AttenteProposee);
        Assert.Contains(element.Actions, a => a.Libelle == "Ouvrir une attente de réponse, à relancer après 3 jours ouvrés (03/12)");

        _banc.Boite.Valider(element.Id, _banc.Commandes.Id);
        var attente = Assert.Single(_banc.Base.Entrepot.Lister<Attente>());
        Assert.False(attente.Close);
        Assert.Equal(new DateOnly(2026, 12, 7), attente.Butoir);

        var reponse = Banc.Mail("reponse@maison-verdier.example", "julien.fabre@maison-verdier.example", Banc.Moi,
            "RE: Validation de la recette", "Retest confirmé.", inReplyTo: "demande-lot3@cabinet-conseil.example");
        await _banc.ImporterEml("reponse.eml", reponse);
        var aClore = _banc.Boite.AValider()[0];
        Assert.Contains(aClore.Actions, a => a.Type == TypeAction.CloreAttente);

        _banc.Boite.Valider(aClore.Id, _banc.Commandes.Id);
        Assert.True(_banc.Base.Entrepot.Lister<Attente>()[0].Close);
    }

    [Fact]
    public async Task Ne_clot_pas_l_attente_sur_une_reponse_automatique_ni_sur_une_reponse_interne()
    {
        var envoye = Banc.Mail("demande@cabinet-conseil.example", Banc.Moi, "julien.fabre@maison-verdier.example", "Retest", "Pouvez-vous confirmer ?");
        await _banc.ImporterEml("envoye.eml", envoye);
        _banc.Boite.Valider(_banc.Boite.AValider()[0].Id, _banc.Commandes.Id);

        var absence = Banc.Mail("absence@maison-verdier.example", "julien.fabre@maison-verdier.example", Banc.Moi, "Réponse automatique : Retest",
            "Je suis absent.", inReplyTo: "demande@cabinet-conseil.example", enTetes: "Auto-Submitted: auto-replied\n");
        var collegue = Banc.Mail("collegue@cabinet-conseil.example", "marie@cabinet-conseil.example", Banc.Moi, "RE: Retest",
            "Je relance de mon côté.", inReplyTo: "demande@cabinet-conseil.example");
        await _banc.ImporterEml("absence.eml", absence);
        await _banc.ImporterEml("collegue.eml", collegue);

        Assert.All(_banc.Boite.AValider(), e => Assert.DoesNotContain(e.Actions, a => a.Type == TypeAction.CloreAttente));
    }

    [Fact]
    public async Task Annule_le_dernier_classement()
    {
        await _banc.ImporterEml("dc07.eml", Dc07);
        var element = _banc.Boite.AValider()[0];
        _banc.Boite.Valider(element.Id, _banc.Commandes.Id);

        var annulation = _banc.Boite.AnnulerDernier();

        Assert.Equal("Classement annulé : l'élément est de retour dans la boîte d'entrée.", annulation?.Message);
        Assert.Single(_banc.Boite.AValider());
        Assert.Empty(_banc.Base.Entrepot.Lister<Echange>());
        Assert.Empty(_banc.Base.Entrepot.Lister<Tache>());
        Assert.Empty(_banc.Base.Entrepot.Lister<RegleClassement>());
        Assert.Empty(_banc.Base.Base.Recherche.Chercher("acomptes"));
        Assert.Null(_banc.Boite.AnnulerDernier());
    }

    [Fact]
    public async Task Ignore_un_element_et_permet_de_revenir_en_arriere()
    {
        await _banc.ImporterEml("dc07.eml", Dc07);
        var element = _banc.Boite.AValider()[0];

        Assert.Equal("Élément ignoré. Il reste dans l'historique d'import pendant 30 jours.", _banc.Boite.Ignorer(element.Id).Message);
        Assert.Empty(_banc.Boite.AValider());

        _banc.Boite.AnnulerDernier();
        Assert.Single(_banc.Boite.AValider());
    }

    [Fact]
    public async Task Refuse_de_traiter_deux_fois_un_element()
    {
        await _banc.ImporterEml("dc07.eml", Dc07);
        var element = _banc.Boite.AValider()[0];
        _banc.Boite.Valider(element.Id, _banc.Portail.Id);

        var erreur = Assert.Throws<InvalidOperationException>(() => _banc.Boite.Valider(element.Id, _banc.Portail.Id));

        Assert.Equal("Cet élément a déjà été traité. Actualiser la boîte d'entrée.", erreur.Message);
    }

    [Fact]
    public async Task Annule_un_import_en_bloc_et_permet_de_le_reimporter()
    {
        var compteRendu = await _banc.ImporterEml("dc07.eml", Dc07);
        _banc.Boite.Valider(_banc.Boite.AValider()[0].Id, _banc.Portail.Id);

        var resultat = _banc.Boite.AnnulerImport(compteRendu.ImportId);

        Assert.Equal("Import annulé : 1 élément retiré. Les fichiers pourront être réimportés.", resultat.Message);
        Assert.Empty(_banc.Base.Entrepot.Lister<Echange>());
        Assert.Empty(_banc.Base.Entrepot.Lister<Tache>());
        Assert.Empty(_banc.Boite.AValider());
        Assert.Equal("1 nouveau, 0 doublon", (await _banc.ImporterEml("dc07.eml", Dc07)).Message);
    }

    [Fact]
    public async Task Refuse_d_annuler_un_import_de_plus_de_30_jours()
    {
        var compteRendu = await _banc.ImporterEml("dc07.eml", Dc07);
        _banc.Base.Horloge.Avancer(TimeSpan.FromDays(31));

        var erreur = Assert.Throws<InvalidOperationException>(() => _banc.Boite.AnnulerImport(compteRendu.ImportId));

        Assert.StartsWith("L'import du 01/12/2026 date de plus de 30 jours", erreur.Message);
    }

    [Fact]
    public async Task Met_a_jour_le_budget_depuis_un_csv_et_sait_revenir_a_l_ancienne_valeur()
    {
        _banc.Base.Entrepot.Enregistrer(new LigneBudgetaire
        {
            ProjetId = _banc.Portail.Id, Libelle = "Spécifications", Prevu = 42, Consomme = 30, ResteAFaire = 12, MajLe = new DateOnly(2026, 11, 20),
        });
        var csv = Encoding.UTF8.GetBytes("Ligne budgétaire;Prévu;Consommé;Reste à faire\nSpécifications;42;44;5\nRecette;36;10;20\n");

        await _banc.Import.ImporterFichierAsync("budget-portail.csv", csv);
        var element = _banc.Boite.AValider()[0];
        Assert.Equal("Mettre à jour 2 lignes budgétaires", Assert.Single(element.Actions).Libelle);

        _banc.Boite.Valider(element.Id, _banc.Portail.Id);
        var lignes = _banc.Base.Entrepot.ListerParProjet<LigneBudgetaire>(_banc.Portail.Id).OrderBy(l => l.Libelle).ToList();
        Assert.Equal(2, lignes.Count);
        Assert.Equal(44m, lignes.Single(l => l.Libelle == "Spécifications").Consomme);
        Assert.Equal(new DateOnly(2026, 12, 1), lignes[0].MajLe);

        _banc.Boite.AnnulerDernier();
        var restaurees = _banc.Base.Entrepot.ListerParProjet<LigneBudgetaire>(_banc.Portail.Id);
        Assert.Equal(30m, Assert.Single(restaurees).Consomme);
    }

    [Fact]
    public async Task Ajoute_une_reunion_aux_jalons()
    {
        const string ics = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//x//FR\r\nBEGIN:VEVENT\r\nUID:copil@cordier\r\nDTSTAMP:20261125T090000Z\r\nDTSTART:20261210T130000Z\r\nSUMMARY:Comité de pilotage DC-07\r\nORGANIZER:mailto:helene.brun@cordier-logistique.example\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";

        await _banc.Import.ImporterFichierAsync("copil.ics", Encoding.UTF8.GetBytes(ics));
        var element = _banc.Boite.AValider()[0];
        _banc.Boite.Valider(element.Id, element.Proposition.ProjetId!.Value);

        var jalon = Assert.Single(_banc.Base.Entrepot.ListerParProjet<Jalon>(_banc.Portail.Id));
        Assert.Equal(new DateOnly(2026, 12, 10), jalon.Date);
        Assert.Equal("Comité de pilotage DC-07", jalon.Libelle);
    }

    [Fact]
    public async Task Garde_seulement_les_actions_retenues_et_respecte_la_case_decochee()
    {
        var envoye = Banc.Mail("x@cabinet-conseil.example", Banc.Moi, "julien.fabre@maison-verdier.example", "Retest", "Pouvez-vous confirmer ?");
        await _banc.ImporterEml("envoye.eml", envoye);

        _banc.Boite.Valider(_banc.Boite.AValider()[0].Id, _banc.Commandes.Id, new ChoixValidation(Attente: false));

        Assert.Empty(_banc.Base.Entrepot.Lister<Attente>());
    }

    [Fact]
    public void Decoupe_un_fil_Teams_colle_en_elements_distincts()
    {
        var compteRendu = _banc.Import.ImporterTexte("[30/11 10:42] Hélène Brun\nPouvez-vous chiffrer la DC-07 ?\n[30/11 11:05] Léopold\nOui, demain.");

        Assert.Equal("2 nouveaux, 0 doublon", compteRendu.Message);
        Assert.Contains(_banc.Boite.AValider(), e => e.Proposition.ProjetId == _banc.Portail.Id);
    }

    [Fact]
    public async Task Signale_clairement_un_fichier_illisible_sans_rien_enregistrer()
    {
        var erreur = await Assert.ThrowsAsync<Ports.LectureImpossibleException>(() => _banc.Import.ImporterFichierAsync("abime.xlsx", [1, 2, 3]));

        Assert.Contains("Réessayer, ou l'ignorer.", erreur.Message);
        Assert.Empty(_banc.Base.Entrepot.Lister<Domain.Import.Import>());
    }
}

/// <summary>Tickets d'un outil de support importés en tâches, mis à jour au réimport (décision A29).</summary>
public sealed class TicketsSupportTests : IDisposable
{
    private readonly Banc _banc = new();

    public void Dispose() => _banc.Dispose();

    private async Task<string> ImporterEtValider(string nom, string csv)
    {
        await _banc.Import.ImporterFichierAsync(nom, Encoding.UTF8.GetBytes(csv));
        var element = Assert.Single(_banc.Boite.AValider());
        return _banc.Boite.Valider(element.Id, _banc.Commandes.Id).Message;
    }

    private List<Tache> Taches() => _banc.Base.Entrepot.ListerParProjet<Tache>(_banc.Commandes.Id).OrderBy(t => t.ReferenceExterne).ToList();

    [Fact]
    public async Task Cree_une_tache_par_ticket_ouvert()
    {
        var message = await ImporterEtValider("export-1.csv",
            "ID;Titre;Statut;Priorité;Date d'échéance\n4512;Erreur à l'export CSV;En cours;Haute;27/11/2026\n4518;Filtre par date;Nouveau;Moyenne;\n4490;Lenteur;Résolu;Urgente;20/11/2026\n");

        Assert.Equal("Classé dans Gestion des commandes · 2 actions ajoutées.", message);
        var taches = Taches();
        Assert.Equal(["4512", "4518"], taches.Select(t => t.ReferenceExterne));
        Assert.Equal(Priorite.Haute, taches[0].Priorite);
        Assert.Equal("En cours", taches[0].StatutExterne);
    }

    [Fact]
    public async Task Met_a_jour_les_taches_au_reimport_d_un_export_plus_recent()
    {
        await ImporterEtValider("export-lundi.csv", "ID;Titre;Statut;Date d'échéance\n4512;Erreur à l'export CSV;En cours;27/11/2026\n4518;Filtre par date;Nouveau;\n");

        await ImporterEtValider("export-mardi.csv", "ID;Titre;Statut;Date d'échéance\n4512;Erreur à l'export CSV;Résolu;27/11/2026\n4518;Filtre par date et par client;Nouveau;10/12/2026\n4530;Nouveau ticket;Nouveau;\n");

        var taches = Taches();
        Assert.Equal(["4512", "4518", "4530"], taches.Select(t => t.ReferenceExterne));
        Assert.True(taches[0].Faite);
        Assert.Equal(new DateOnly(2026, 12, 1), taches[0].FaiteLe);
        Assert.Equal("Filtre par date et par client", taches[1].Titre);
        Assert.Equal(new DateOnly(2026, 12, 10), taches[1].Echeance);
    }

    [Fact]
    public async Task Annule_la_mise_a_jour_des_tickets()
    {
        await ImporterEtValider("export-lundi.csv", "ID;Titre;Statut\n4512;Erreur à l'export CSV;En cours\n");
        await ImporterEtValider("export-mardi.csv", "ID;Titre;Statut\n4512;Erreur à l'export CSV;Résolu\n4530;Nouveau ticket;Nouveau\n");

        _banc.Boite.AnnulerDernier();

        var tache = Assert.Single(Taches());
        Assert.False(tache.Faite);
        Assert.Equal("En cours", tache.StatutExterne);
    }

    [Fact]
    public async Task Range_les_tickets_dans_le_module_indique_par_l_export()
    {
        _banc.Base.Entrepot.Enregistrer(_banc.Commandes with { Modules = ["AMS", "PIFI"] });

        await ImporterEtValider("export.csv", "ID;Titre;Statut;Module\n4512;Export des engagements;En cours;pifi\n4513;Droits;Nouveau;Inconnu\n");

        var taches = Taches();
        Assert.Equal("PIFI", taches[0].Module);
        Assert.Null(taches[1].Module);
    }

    [Fact]
    public async Task Repartit_un_export_de_plusieurs_projets_jira_et_deduit_le_module_des_etiquettes()
    {
        // « Gestion des commandes » reçoit le projet Jira CMD (mot-clé) ; « Portail » reçoit PORTAIL (même nom).
        _banc.Base.Entrepot.Enregistrer(_banc.Commandes with { Modules = ["AMS", "PIFI"], MotsCles = ["CMD"] });
        var csv = string.Join('\n',
            "Résumé;Clé de ticket;État;Clé de projet;Nom du projet;Priorité;Date d'échéance;Étiquettes;Étiquettes;Journal de travail",
            "PIFI - Export en erreur;CMD-1;1- A faire;CMD;Commandes Jira;Highest;25/déc./26 12:00 AM;PIFI_retours;SpecOK;x",
            "Filtre par client;CMD-2;8- Livré en prod;CMD;Commandes Jira;Medium;;AMS_evolution;;x",
            "Ancien ticket;CMD-3;9- Terminé;CMD;Commandes Jira;Medium;;;;x",
            "Page d'accueil;PORTAIL-1;4- In Review;PORTAIL;Portail;Medium;;;;x",
            "Projet inconnu;FAGI-1;1- A faire;FAGI;FAGI;Medium;;;;x") + "\n";
        await _banc.Import.ImporterFichierAsync("JIRA.csv", Encoding.UTF8.GetBytes(csv));
        var element = Assert.Single(_banc.Boite.AValider());

        Assert.Contains("Répartition", element.ResumeTableau, StringComparison.Ordinal);
        Assert.Contains("FAGI → ignoré", element.ResumeTableau, StringComparison.Ordinal);
        Assert.DoesNotContain("Journal de travail", element.ResumeTableau, StringComparison.Ordinal);
        Assert.DoesNotContain("Journal de travail", element.Contenu.Tableau!.Colonnes);

        _banc.Boite.Valider(element.Id, _banc.Commandes.Id);

        var commandes = Taches();
        var tache = Assert.Single(commandes);
        Assert.Equal("CMD-1", tache.ReferenceExterne);
        Assert.Equal("PIFI", tache.Module);
        Assert.Equal(Priorite.Haute, tache.Priorite);
        Assert.Equal(new DateOnly(2026, 12, 25), tache.Echeance);
        var portail = Assert.Single(_banc.Base.Entrepot.ListerParProjet<Tache>(_banc.Portail.Id));
        Assert.Equal("PORTAIL-1", portail.ReferenceExterne);
        Assert.Null(portail.EchangeSourceId);
    }

    private List<Attente> Attentes() => _banc.Base.Entrepot.ListerParProjet<Attente>(_banc.Commandes.Id).OrderBy(a => a.ReferenceExterne).ToList();

    [Fact]
    public async Task Un_ticket_livre_devient_une_attente_client_datee_de_sa_mise_a_jour()
    {
        var entete = "Clé de ticket;Résumé;État;Mise à jour\n";
        await ImporterEtValider("lundi.csv", entete +
            "CMD-1;Export des engagements;6- Livré en preprod;15/sept./26 10:00 AM\n" +
            "CMD-2;Filtre par client;8- Livré en prod;20/nov./26 10:00 AM\n" +
            "CMD-3;Droits de lecture;2- En cours de dev;01/déc./26 10:00 AM\n");

        Assert.Equal(["CMD-3"], Taches().Select(t => t.ReferenceExterne));
        var attentes = Attentes();
        Assert.Equal(["CMD-1", "CMD-2"], attentes.Select(a => a.ReferenceExterne));
        Assert.Equal(new DateOnly(2026, 9, 15), attentes[0].EnvoyeLe);
        Assert.Equal("Validation de « Export des engagements » (CMD-1), livré en preprod", attentes[0].Attendu);
        Assert.All(attentes, a => Assert.False(a.Close));
    }

    [Fact]
    public async Task Ferme_l_attente_quand_le_ticket_est_termine_et_la_rouvre_en_tache_s_il_est_renvoye_en_dev()
    {
        var entete = "Clé de ticket;Résumé;État;Mise à jour\n";
        await ImporterEtValider("lundi.csv", entete +
            "CMD-1;Export;6- Livré en preprod;15/sept./26 10:00 AM\nCMD-2;Filtre;6- Livré en preprod;15/sept./26 10:00 AM\nCMD-3;Droits;4- In Review;01/déc./26 10:00 AM\n");

        await ImporterEtValider("mardi.csv", entete +
            "CMD-1;Export;9- Terminé;01/déc./26 10:00 AM\nCMD-2;Filtre;2- En cours de dev;01/déc./26 10:00 AM\nCMD-3;Droits;6- Livré en preprod;01/déc./26 10:00 AM\n");

        var attentes = Attentes();
        Assert.True(attentes.Single(a => a.ReferenceExterne == "CMD-1").Close);
        Assert.True(attentes.Single(a => a.ReferenceExterne == "CMD-2").Close);
        Assert.False(attentes.Single(a => a.ReferenceExterne == "CMD-3").Close);
        var taches = Taches();
        Assert.True(taches.Single(t => t.ReferenceExterne == "CMD-3").Faite);   // livré : la tâche est faite
        Assert.Contains(taches, t => t.ReferenceExterne == "CMD-2" && !t.Faite);
    }
}

/// <summary>Import d'une archive Outlook : un seul import annulable, des milliers de messages, des pièces jointes au coffre (décision A48).</summary>
public sealed class ImportArchiveTests : IDisposable
{
    private readonly Banc _banc = new();

    public void Dispose() => _banc.Dispose();

    private static (Domain.Import.ContenuImporte, IReadOnlyDictionary<string, byte[]>) Mail(int k, byte[]? piece = null)
    {
        var pieces = new Dictionary<string, byte[]>();
        var jointes = new List<Domain.Import.PieceJointe>();
        if (piece is not null)
        {
            var empreinte = Domain.Import.Empreinte.DepuisOctets(piece);
            pieces[empreinte] = piece;
            jointes.Add(new Domain.Import.PieceJointe("cahier.pdf", piece.Length, empreinte));
        }

        return (new Domain.Import.ContenuImporte
        {
            Source = Domain.Import.TypeSource.Mail,
            NomFichier = "archive.pst › Boîte de réception/Cordier",
            MessageId = $"<m{k}@cordier-logistique.example>",
            De = new Domain.Import.Adresse("Hélène Brun", "helene.brun@cordier-logistique.example"),
            A = [new Domain.Import.Adresse("Moi", Banc.Moi)],
            Date = new DateTimeOffset(2026, 11, 2, 9, 0, 0, TimeSpan.FromHours(1)).AddMinutes(k),
            Objet = $"Point {k} sur DC-07",
            Corps = $"Bonjour, pouvez-vous valider le point {k} avant le 10/12 ? Merci.",
            PiecesJointes = jointes,
        }, pieces);
    }

    [Fact]
    public void Range_toute_une_archive_dans_un_seul_import_annulable_en_bloc()
    {
        var progres = new List<int>();

        var compte = _banc.Import.ImporterArchive("archive.pst", Enumerable.Range(1, 120).Select(k => Mail(k)), progres.Add);

        Assert.Equal(120, compte.Nouveaux);
        Assert.Equal(0, compte.Doublons);
        Assert.Equal(120, _banc.Boite.AValider().Count);
        Assert.Single(_banc.Base.Entrepot.Lister<Domain.Import.Import>());
        Assert.Equal(120, progres.Last());

        _banc.Boite.AnnulerImport(compte.ImportId);

        Assert.Empty(_banc.Boite.AValider());
    }

    [Fact]
    public void Ignore_les_messages_deja_importes_au_second_passage_de_la_meme_archive()
    {
        _banc.Import.ImporterArchive("archive.pst", Enumerable.Range(1, 30).Select(k => Mail(k)));

        var second = _banc.Import.ImporterArchive("archive.pst", Enumerable.Range(1, 40).Select(k => Mail(k)));

        Assert.Equal(10, second.Nouveaux);
        Assert.Equal(30, second.Doublons);
    }

    [Fact]
    public void Range_les_pieces_jointes_dans_le_coffre_chiffre_sans_copier_l_archive()
    {
        var piece = System.Text.Encoding.UTF8.GetBytes("Cahier de paramétrage confidentiel v1.1");

        _banc.Import.ImporterArchive("archive.pst", [Mail(1, piece)]);

        Assert.Contains(Domain.Import.Empreinte.DepuisOctets(piece), _banc.Base.Coffre.Lister());
        Assert.Equal(2, _banc.Base.Coffre.Lister().Count());   // la pièce jointe + le court descriptif de l'archive
    }

    [Fact]
    public void Un_message_peut_etre_classe_comme_un_mail_importe_a_la_main()
    {
        _banc.Import.ImporterArchive("archive.pst", [Mail(1)]);
        var element = Assert.Single(_banc.Boite.AValider());

        Assert.Equal(_banc.Portail.Id, element.Proposition.ProjetId);   // le mot-clé DC-07 du projet suffit
        _banc.Boite.Valider(element.Id, _banc.Portail.Id);
        Assert.Empty(_banc.Boite.AValider());
    }
}
