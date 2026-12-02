using Cockpit.Application.Import;
using Cockpit.Domain.Import;
using Cockpit.Domain.Projets;

namespace Cockpit.Application.Tests.Import;

/// <summary>
/// Rangement automatique d'une grosse archive (décision A52) : le nom du projet entre crochets dans l'objet suffit à classer,
/// sans créer de tâche ni d'attente, et tout reste annulable en bloc.
/// </summary>
public sealed class RangementAutomatiqueTests : IDisposable
{
    private readonly Banc _banc = new();

    public RangementAutomatiqueTests() =>
        _banc.Base.Entrepot.Enregistrer(_banc.Base.Entrepot.Lire<Profil>(Profil.IdUnique)! with { RangementAuto = NiveauRangement.Surs });

    public void Dispose() => _banc.Dispose();

    private static (ContenuImporte, IReadOnlyDictionary<string, byte[]>) Mail(int k, string objet, string de = "helene.brun@cordier-logistique.example") =>
        (new ContenuImporte
        {
            Source = TypeSource.Mail,
            MessageId = $"<r{k}@exemple.example>",
            De = new Adresse("Expéditeur", de),
            A = [new Adresse("Moi", Banc.Moi)],
            Date = new DateTimeOffset(2026, 11, 2, 9, 0, 0, TimeSpan.FromHours(1)).AddMinutes(k),
            Objet = objet,
            Corps = $"Bonjour, pouvez-vous valider le point {k} avant le 10/12 ? Merci.",
        }, new Dictionary<string, byte[]>());

    private CompteRenduImport Archive(params (ContenuImporte, IReadOnlyDictionary<string, byte[]>)[] mails) =>
        _banc.Import.ImporterArchive("archive.pst", mails);

    [Fact]
    public void Propose_le_projet_nomme_entre_crochets_meme_si_le_domaine_dit_autre_chose()
    {
        Archive(Mail(1, "[Gestion des commandes] Avoirs", "helene.brun@cordier-logistique.example"));

        var element = Assert.Single(_banc.Boite.AValider());
        Assert.Equal(_banc.Commandes.Id, element.Proposition.ProjetId);
        Assert.Equal(OrigineProposition.Crochets, element.Proposition.Origine);
        Assert.Equal(1, _banc.Boite.NombreDeSurs());
    }

    [Fact]
    public void Range_les_surs_sans_creer_de_tache_et_laisse_les_autres_a_valider()
    {
        var compte = Archive(
            Mail(1, "[Portail Fournisseurs] Point 1"),
            Mail(2, "RE: [Portail Fournisseurs] Point 2"),
            Mail(3, "[Gestion des commandes] Avoirs"),
            Mail(4, "Sans étiquette"),
            Mail(5, "[Inconnu] Autre chose"));

        var resultat = _banc.Boite.RangerLesSurs(compte.ImportId);

        Assert.Equal(3, resultat.Ranges);
        Assert.Equal([("Portail Fournisseurs", 2), ("Gestion des commandes", 1)], resultat.ParProjet);
        Assert.Contains("3 mails rangés dans 2 projets", resultat.Message);
        Assert.Equal(2, _banc.Boite.AValider().Count);
        Assert.Equal(2, _banc.Base.Entrepot.ListerParProjet<Echange>(_banc.Portail.Id).Count);
        Assert.Single(_banc.Base.Entrepot.ListerParProjet<Echange>(_banc.Commandes.Id));
        // Mails du mois : leur demande (« valider avant le 10/12 ») devient une tâche ; l'archive, elle, n'en crée pas (voir plus bas).
        Assert.NotEmpty(_banc.Base.Entrepot.ListerParProjet<Tache>(_banc.Portail.Id));
        Assert.NotEmpty(_banc.Base.Base.Recherche.Chercher("Avoirs"));
    }

    [Fact]
    public void Ne_range_que_l_import_demande()
    {
        var premier = Archive(Mail(1, "[Portail Fournisseurs] A"));
        var second = _banc.Import.ImporterArchive("autre.pst", [Mail(2, "[Portail Fournisseurs] B")]);

        var resultat = _banc.Boite.RangerLesSurs(second.ImportId);

        Assert.Equal(1, resultat.Ranges);
        Assert.Equal(premier.ImportId, Assert.Single(_banc.Boite.AValider()).ImportId);
    }

    [Fact]
    public void Annule_le_rangement_en_bloc_et_remet_les_mails_dans_la_boite()
    {
        Archive(Mail(1, "[Portail Fournisseurs] A"), Mail(2, "[Portail Fournisseurs] B"));
        _banc.Boite.RangerLesSurs();
        Assert.Empty(_banc.Boite.AValider());

        var resultat = _banc.Boite.AnnulerRangementAutomatique();

        Assert.Equal("2 mails remis dans la boîte d'entrée.", resultat.Message);
        Assert.Equal(2, _banc.Boite.AValider().Count);
        Assert.Empty(_banc.Base.Entrepot.ListerParProjet<Echange>(_banc.Portail.Id));
        Assert.All(_banc.Boite.AValider(), e => Assert.False(e.RangeAutomatiquement));
    }

    [Fact]
    public void L_annulation_ne_touche_pas_ce_que_l_utilisateur_a_valide_lui_meme()
    {
        Archive(Mail(1, "[Portail Fournisseurs] A"), Mail(2, "[Portail Fournisseurs] B"));
        var main = _banc.Boite.AValider()[0];
        _banc.Boite.Valider(main.Id, _banc.Portail.Id);
        _banc.Boite.RangerLesSurs();

        _banc.Boite.AnnulerRangementAutomatique();

        Assert.Single(_banc.Boite.AValider());
        Assert.Single(_banc.Base.Entrepot.ListerParProjet<Echange>(_banc.Portail.Id));
    }

    [Fact]
    public void Ecarte_a_l_import_les_messages_sans_projet_reconnu_quand_on_le_demande()
    {
        var compte = _banc.Import.ImporterArchive("archive.pst",
            [Mail(1, "[Portail Fournisseurs] A"), Mail(2, "Newsletter"), Mail(3, "[Urgent] Autre")],
            options: new OptionsImport(IgnorerSansProjetReconnu: true));

        Assert.Equal(1, compte.Nouveaux);
        Assert.Equal(2, compte.Ecartes);
        Assert.Single(_banc.Boite.AValider());
    }

    [Fact]
    public void Un_message_ecarte_pourra_etre_importe_plus_tard()
    {
        _banc.Import.ImporterArchive("archive.pst", [Mail(1, "Newsletter")], options: new OptionsImport(true));

        var plus_tard = _banc.Import.ImporterArchive("archive.pst", [Mail(1, "Newsletter")]);

        Assert.Equal(1, plus_tard.Nouveaux);
        Assert.Equal(0, plus_tard.Ecartes);
    }

    [Fact]
    public void Dit_pourquoi_rien_n_est_range()
    {
        Archive(Mail(1, "Sans étiquette"));

        var resultat = _banc.Boite.RangerLesSurs();

        Assert.Equal(0, resultat.Ranges);
        Assert.Contains("entre crochets", resultat.Message);
    }

    [Fact]
    public void La_vue_annonce_les_mails_surs_et_les_rangements_annulables()
    {
        Archive(Mail(1, "[Portail Fournisseurs] A"), Mail(2, "Sans étiquette"));

        var avant = VueBoiteEntree.Construire(_banc.Base.Entrepot, _banc.Boite, _banc.Base.Horloge);
        _banc.Boite.RangerLesSurs();
        var apres = VueBoiteEntree.Construire(_banc.Base.Entrepot, _banc.Boite, _banc.Base.Horloge);

        Assert.Equal((1, 0), (avant.Surs, avant.RangesAutomatiquement));
        Assert.Equal((0, 1), (apres.Surs, apres.RangesAutomatiquement));
    }

    [Fact]
    public void A_l_import_range_selon_le_reglage_et_ignore_les_reponses_automatiques()
    {
        _banc.Base.Entrepot.Enregistrer(_banc.Base.Entrepot.Lire<Profil>(Profil.IdUnique)! with { RangementAuto = NiveauRangement.Probables });
        var compte = Archive(
            Mail(1, "[Portail Fournisseurs] Sûr"),
            Mail(2, "Question sans crochets"),                               // domaine du client : probable
            Mail(3, "Absence", "inconnu@autre.example") with { Item1 = Mail(3, "Absence").Item1 with { ReponseAutomatique = true } });

        var (ranges, ignores) = _banc.Boite.AppliquerAuto(compte.ImportId);

        Assert.Equal((2, 1), (ranges, ignores));
        Assert.Empty(_banc.Boite.AValider());
    }

    [Fact]
    public void Le_reglage_surs_seulement_laisse_les_probables_a_valider_et_aucun_ne_range_rien()
    {
        var profil = _banc.Base.Entrepot.Lire<Profil>(Profil.IdUnique)!;
        _banc.Base.Entrepot.Enregistrer(profil with { RangementAuto = NiveauRangement.Surs });
        var compte = Archive(Mail(1, "[Portail Fournisseurs] Sûr"), Mail(2, "Question sans crochets"));

        Assert.Equal(1, _banc.Boite.AppliquerAuto(compte.ImportId).Ranges);
        Assert.Single(_banc.Boite.AValider());

        _banc.Base.Entrepot.Enregistrer(profil with { RangementAuto = NiveauRangement.Aucun });
        Assert.Equal(0, _banc.Boite.AppliquerAuto(compte.ImportId).Ranges);
        Assert.Single(_banc.Boite.AValider());
    }

    [Fact]
    public void Calcule_le_taux_de_corrections_des_classements_faits_a_la_main()
    {
        var compte = Archive(Mail(1, "Question A"), Mail(2, "Question B"), Mail(3, "Question C"), Mail(4, "Question D"));
        var elements = _banc.Boite.AValider();
        _banc.Boite.Valider(elements[0].Id, _banc.Portail.Id);
        _banc.Boite.Valider(elements[1].Id, _banc.Portail.Id);
        _banc.Boite.Valider(elements[2].Id, _banc.Portail.Id);
        _banc.Boite.Valider(elements[3].Id, _banc.Commandes.Id);   // proposition changée

        Assert.Equal((4, 1), _banc.Boite.TauxDeCorrections());
    }

    [Fact]
    public void La_vue_n_envoie_que_les_plus_recents_mais_annonce_le_total()
    {
        Archive([.. Enumerable.Range(1, VueBoiteEntree.Plafond + 50).Select(k => Mail(k, $"Sans étiquette {k}", "x@autre.example"))]);

        var vue = VueBoiteEntree.Construire(_banc.Base.Entrepot, _banc.Boite, _banc.Base.Horloge);

        Assert.Equal(VueBoiteEntree.Plafond, vue.Elements.Count);
        Assert.Equal(VueBoiteEntree.Plafond + 50, vue.Total);
        Assert.Equal("Sans étiquette " + (VueBoiteEntree.Plafond + 50), vue.Elements[0].Titre);   // les plus récents d'abord
    }

    [Fact]
    public void Les_mails_ranges_sont_retrouvables_par_la_recherche_sans_reindexer_deux_fois()
    {
        var compte = Archive(Mail(1, "[Portail Fournisseurs] Avoirs de novembre"), Mail(2, "[Portail Fournisseurs] Acomptes"));

        _banc.Boite.RangerLesSurs(compte.ImportId);

        Assert.Single(_banc.Base.Base.Recherche.Chercher("avoirs"));
        Assert.Single(_banc.Base.Base.Recherche.Chercher("acomptes"));
    }

    private static (ContenuImporte, IReadOnlyDictionary<string, byte[]>) MailLe(int k, string objet, string de, DateTimeOffset date, string corps = "Bonjour, pouvez-vous valider le point avant le 10/12 ? Merci.") =>
        (new ContenuImporte
        {
            Source = TypeSource.Mail, MessageId = $"<z{k}@exemple.example>", De = new Adresse("X", de), A = [new Adresse("Moi", Banc.Moi)],
            Date = date, Objet = objet, Corps = corps,
        }, new Dictionary<string, byte[]>());

    [Fact]
    public void Les_mails_d_avant_le_mois_dernier_sont_des_archives_ranges_sans_action_et_hors_de_la_vue_du_jour()
    {
        var maintenant = _banc.Base.Horloge.Maintenant;
        var ancien = maintenant.AddMonths(-4);
        var compte = Archive(MailLe(1, "[Portail Fournisseurs] Ancien", "a@cordier-logistique.example", ancien), MailLe(2, "Sans étiquette ancien", "z@autre.example", ancien),
            MailLe(3, "[Portail Fournisseurs] Récent", "a@cordier-logistique.example", maintenant.AddDays(-3)));

        var avant = VueBoiteEntree.Construire(_banc.Base.Entrepot, _banc.Boite, _banc.Base.Horloge);
        Assert.Equal(2, avant.Archives);
        Assert.Equal(1, avant.Total);                                          // seul le mail récent est dans la vue du jour
        _banc.Boite.RangerLesSurs(compte.ImportId);

        var taches = _banc.Base.Entrepot.ListerParProjet<Tache>(_banc.Portail.Id);
        Assert.Single(taches);                                                  // seulement celle du mail récent
        Assert.Equal(2, _banc.Base.Entrepot.ListerParProjet<Echange>(_banc.Portail.Id).Count);
        var archives = VueBoiteEntree.Construire(_banc.Base.Entrepot, _banc.Boite, _banc.Base.Horloge, archives: true);
        Assert.Equal("Sans étiquette ancien", Assert.Single(archives.Elements).Titre);
        Assert.Empty(VueBoiteEntree.Construire(_banc.Base.Entrepot, _banc.Boite, _banc.Base.Horloge).Elements);
    }

    [Fact]
    public void Une_notification_jira_est_rattachee_au_projet_par_le_prefixe_et_garde_ses_tickets()
    {
        _banc.Base.Entrepot.Enregistrer(new Tache { ProjetId = _banc.Portail.Id, Titre = "Ticket connu", ReferenceExterne = "AMS-5" });
        var maintenant = _banc.Base.Horloge.Maintenant;
        var compte = Archive(
            MailLe(1, "[JIRA] (AMS-12) Mise à jour du ticket", "jira@aidimpact.atlassian.net", maintenant.AddDays(-1), "Le statut est passé à En cours."),
            MailLe(2, "[JIRA] (XYZ-9) Autre ticket", "jira@aidimpact.atlassian.net", maintenant.AddDays(-1), "Commentaire ajouté."));

        var element = _banc.Boite.AValider().Single(e => e.Contenu.Objet.Contains("AMS-12"));
        Assert.Equal((NatureMail.NotificationJira, OrigineProposition.TicketJira), (element.Nature, element.Proposition.Origine));
        Assert.Equal(["AMS-12"], element.Tickets);
        Assert.Equal(_banc.Portail.Id, element.Proposition.ProjetId);

        _banc.Boite.RangerLesSurs(compte.ImportId);

        var echange = Assert.Single(_banc.Base.Entrepot.ListerParProjet<Echange>(_banc.Portail.Id));
        Assert.Equal(["AMS-12"], echange.Tickets);
        Assert.Equal("Notification Jira", echange.Nature);
        Assert.Single(_banc.Boite.AValider());                                  // XYZ inconnu : reste à valider
        Assert.Single(_banc.Base.Base.Recherche.Chercher("AMS"));
    }

    [Fact]
    public void Apprend_le_domaine_du_client_sur_les_mails_surs_puis_reclasse_les_autres()
    {
        _banc.Base.Entrepot.Enregistrer(_banc.Base.Entrepot.Lire<Profil>(Profil.IdUnique)! with { RangementAuto = NiveauRangement.Probables });
        var maintenant = _banc.Base.Horloge.Maintenant;
        var compte = Archive(
            MailLe(1, "[Gestion des commandes] Avoirs", "a@nouveau-client.example", maintenant.AddDays(-2)),
            MailLe(2, "Une question sur la facture", "b@nouveau-client.example", maintenant.AddDays(-1)),
            MailLe(3, "Offre promotionnelle", "pub@gmail.com", maintenant.AddDays(-1)));

        var (ranges, _) = _banc.Boite.AppliquerAuto(compte.ImportId);

        Assert.Equal(2, ranges);                                                // le sûr, puis le mail du même domaine
        var client = _banc.Base.Entrepot.Lister<Client>().Single(c => c.Nom == "Maison Verdier");
        Assert.Contains("nouveau-client.example", client.Domaines);
        Assert.DoesNotContain("gmail.com", client.Domaines);                    // messagerie publique : jamais apprise
        Assert.Equal(2, _banc.Base.Entrepot.ListerParProjet<Echange>(_banc.Commandes.Id).Count);
        Assert.Equal("Offre promotionnelle", Assert.Single(_banc.Boite.AValider()).Contenu.Objet);
    }

    [Fact]
    public void Le_rangement_apprend_aussi_le_prefixe_de_ticket_et_s_annule_avec_ses_apprentissages()
    {
        var maintenant = _banc.Base.Horloge.Maintenant;
        var compte = Archive(MailLe(1, "[Portail Fournisseurs] Point sur AMS-77", "a@nouveau-client.example", maintenant.AddDays(-1)));

        _banc.Boite.RangerLesSurs(compte.ImportId);

        Assert.Contains(_banc.Base.Entrepot.Lister<RegleClassement>(), r => r is { Type: TypeCondition.PrefixeTicket, Valeur: "AMS" });
        _banc.Boite.AnnulerRangementAutomatique();
        Assert.DoesNotContain(_banc.Base.Entrepot.Lister<RegleClassement>(), r => r.Type == TypeCondition.PrefixeTicket);
        Assert.DoesNotContain("nouveau-client.example", _banc.Base.Entrepot.Lister<Client>().Single(c => c.Nom == "Cordier Logistique").Domaines);
    }
}
