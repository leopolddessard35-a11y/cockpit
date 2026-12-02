using Cockpit.Domain.Import;

namespace Cockpit.Domain.Tests.Import;

/// <summary>Le nom du projet entre crochets dans l'objet décide du classement (décision A52).</summary>
public class EtiquettesObjetTests
{
    private static readonly Guid Acf = Guid.NewGuid();
    private static readonly Guid Fhw = Guid.NewGuid();
    private static readonly Guid Rsf = Guid.NewGuid();

    private static readonly IReadOnlyList<ProjetClassable> Projets =
    [
        new(Acf, "ACF", ["acf.example"], []) { Alias = ["AMS", "PIFI"] },
        new(Fhw, "FHW", ["fhw.example"], ["Wilsdorf"]) { Alias = ["Fondation Hans Wilsdorf"] },
        new(Rsf, "RSF", ["rsf.example"], []),
    ];

    private static ContenuImporte Mail(string objet) => new() { Source = TypeSource.Mail, Objet = objet, De = new Adresse("", "x@y.example") };

    [Theory]
    [InlineData("[ACF] Point du lundi", "ACF")]
    [InlineData("RE: [acf] point", "ACF")]
    [InlineData("TR : [Fhw] MEP de décembre", "FHW")]
    [InlineData("[FHW - MEP] Recette", "FHW")]
    [InlineData("[ACF / AMS] Ticket 214", "ACF")]
    [InlineData("[AMS] Évolution", "ACF")]
    [InlineData("[Fondation Hans Wilsdorf] Devis", "FHW")]
    [InlineData("[Wilsdorf] Devis", "FHW")]
    public void Reconnait_le_projet_nomme_entre_crochets(string objet, string attendu)
    {
        var reconnu = EtiquettesObjet.Reconnaitre(objet, Projets);

        Assert.NotNull(reconnu);
        Assert.Equal(attendu, reconnu.Projet.Nom);
    }

    [Theory]
    [InlineData("ACF sans crochets")]
    [InlineData("[Urgent] Point")]
    [InlineData("[EXTERNE] Information")]
    [InlineData("")]
    public void Ne_decide_rien_sans_etiquette_connue(string objet) =>
        Assert.Null(EtiquettesObjet.Reconnaitre(objet, Projets));

    [Fact]
    public void Ne_decide_rien_si_deux_projets_sont_nommes()
    {
        Assert.Null(EtiquettesObjet.Reconnaitre("[ACF] [RSF] Réunion commune", Projets));
        Assert.Null(EtiquettesObjet.Reconnaitre("[ACF - RSF] Réunion commune", Projets));
    }

    [Fact]
    public void Ne_decide_rien_si_un_nom_designe_deux_projets()
    {
        var doubles = new List<ProjetClassable>(Projets) { new(Guid.NewGuid(), "ACF bis", [], []) { Alias = ["AMS"] } };

        Assert.Null(EtiquettesObjet.Reconnaitre("[AMS] Évolution", doubles));
    }

    [Fact]
    public void Plusieurs_etiquettes_du_meme_projet_suffisent_et_les_autres_sont_ignorees()
    {
        var reconnu = EtiquettesObjet.Reconnaitre("[Urgent] [ACF] [AMS] Point", Projets);

        Assert.Equal("ACF", reconnu?.Projet.Nom);
        Assert.Equal("ACF", reconnu?.Etiquette);
    }

    [Fact]
    public void L_etiquette_passe_avant_le_fil_et_les_regles_et_se_justifie()
    {
        var contexte = new ContexteClassement { Projets = Projets, ProjetDuFil = Rsf };

        var proposition = Classement.Proposer(Mail("RE: [ACF] Point"), contexte);

        Assert.Equal(Acf, proposition.ProjetId);
        Assert.Equal(OrigineProposition.Crochets, proposition.Origine);
        Assert.Equal("Objet : [ACF] désigne « ACF ».", proposition.Raison);
    }

    [Fact]
    public void Seuls_les_mails_et_les_reunions_sont_surs()
    {
        var proposition = Classement.Proposer(Mail("[ACF] Point"), new ContexteClassement { Projets = Projets });

        Assert.True(Classement.EstSure(proposition, Mail("[ACF] Point")));
        Assert.False(Classement.EstSure(proposition, Mail("[ACF] Budget") with { Source = TypeSource.Tableur }));
        Assert.False(Classement.EstSure(proposition with { Origine = OrigineProposition.MotCle }, Mail("[ACF] Point")));
    }

    [Fact]
    public void Les_niveaux_de_rangement_distinguent_surs_et_probables()
    {
        var c = Mail("Point");
        Proposition P(OrigineProposition o) => new(Acf, "x", o);

        Assert.True(Classement.EstSure(P(OrigineProposition.Crochets), c, NiveauRangement.Surs));
        Assert.False(Classement.EstSure(P(OrigineProposition.Fil), c, NiveauRangement.Surs));
        Assert.True(Classement.EstSure(P(OrigineProposition.Fil), c, NiveauRangement.Probables));
        Assert.True(Classement.EstSure(P(OrigineProposition.Regle), c, NiveauRangement.Probables));
        Assert.True(Classement.EstSure(P(OrigineProposition.DomaineClient), c, NiveauRangement.Probables));
        Assert.False(Classement.EstSure(P(OrigineProposition.MotCle), c, NiveauRangement.Probables));      // trop incertain
        Assert.False(Classement.EstSure(P(OrigineProposition.DomaineAmbigu), c, NiveauRangement.Probables));
        Assert.False(Classement.EstSure(P(OrigineProposition.Crochets), c, NiveauRangement.Aucun));
    }

    [Fact]
    public void Un_client_a_plusieurs_projets_sans_mot_cle_est_ambigu()
    {
        var a = new ProjetClassable(Guid.NewGuid(), "Alpha", ["double.example"], []);
        var b = new ProjetClassable(Guid.NewGuid(), "Beta", ["double.example"], []);

        var p = Classement.Proposer(Mail("Bonjour") with { De = new Adresse("", "x@double.example") }, new ContexteClassement { Projets = [a, b] });

        Assert.Equal(OrigineProposition.DomaineAmbigu, p.Origine);
    }

    [Fact]
    public void Le_nom_du_client_ecrit_dans_l_objet_sans_crochets_est_reconnu()
    {
        var projets = new List<ProjetClassable> { new(Acf, "ACF", [], []) { Alias = ["Action contre la Faim", "AMS"] }, new(Fhw, "FHW", [], []) };
        var contexte = new ContexteClassement { Projets = projets };

        var p = Classement.Proposer(Mail("Réunion Action contre la Faim du lundi"), contexte);
        Assert.Equal((Acf, OrigineProposition.NomDansObjet), (p.ProjetId, p.Origine));
        Assert.Equal(Fhw, Classement.Proposer(Mail("Point FHW"), contexte).ProjetId);
        Assert.Equal(OrigineProposition.Aucune, Classement.Proposer(Mail("Point ACF et FHW"), contexte).Origine);   // deux projets : on ne devine pas
    }

    [Fact]
    public void Un_ticket_dont_le_prefixe_appartient_a_un_projet_le_designe()
    {
        var contexte = new ContexteClassement { Projets = Projets, PrefixesTickets = new Dictionary<string, Guid> { ["AMS"] = Acf, ["FHW"] = Fhw } };

        var jira = Classement.Proposer(Mail("[JIRA] (AMS-12) Mis à jour") with { De = new Adresse("", "jira@x.atlassian.net") }, contexte);
        var client = Classement.Proposer(Mail("Question sur AMS-12"), contexte);
        var deux = Classement.Proposer(Mail("AMS-12 et FHW-3"), contexte);

        Assert.Equal((Acf, OrigineProposition.TicketJira), (jira.ProjetId, jira.Origine));
        Assert.Equal((Acf, OrigineProposition.Ticket), (client.ProjetId, client.Origine));
        Assert.NotEqual(OrigineProposition.Ticket, deux.Origine);
        Assert.True(Classement.EstSure(jira, Mail("x"), NiveauRangement.Surs));
        Assert.False(Classement.EstSure(client, Mail("x"), NiveauRangement.Surs));
        Assert.True(Classement.EstSure(client, Mail("x"), NiveauRangement.Probables));
    }

    [Theory]
    [InlineData("ACF", "ACF")]
    [InlineData("ACF\\AMS", "ACF")]
    [InlineData("FHW\\JIRA CLIENT", "FHW")]
    [InlineData("Action contre la Faim", "ACF")]
    [InlineData("acf/pifi", "ACF")]
    public void Le_dossier_d_origine_designe_le_projet_et_passe_avant_le_reste(string dossier, string projet)
    {
        var projets = new List<ProjetClassable> { new(Acf, "ACF", [], []) { Alias = ["Action contre la Faim", "AMS", "PIFI"] }, new(Fhw, "FHW", [], []) };
        var contexte = new ContexteClassement { Projets = projets, ProjetDuFil = Rsf };

        var p = Classement.Proposer(Mail("Point") with { Dossier = dossier }, contexte);

        Assert.Equal(OrigineProposition.Dossier, p.Origine);
        Assert.Equal(projet, projets.Single(x => x.Id == p.ProjetId).Nom);
        Assert.True(Classement.EstSure(p, Mail("x"), NiveauRangement.Surs));
    }

    [Fact]
    public void Un_dossier_sans_projet_est_ignore_et_un_dossier_jira_fait_une_notification()
    {
        var contexte = new ContexteClassement { Projets = Projets };

        Assert.NotEqual(OrigineProposition.Dossier, Classement.Proposer(Mail("Point") with { Dossier = "IMPORT" }, contexte).Origine);
        var jira = Mail("Un commentaire") with { Dossier = "ACF\\JIRA INT", De = new Adresse("", "x@client.example") };
        Assert.True(NaturesMail.EstNotificationJira(jira));
        Assert.Equal(NatureMail.NotificationJira, NaturesMail.Analyser(jira, Sens.Recu).Nature);
    }
}
