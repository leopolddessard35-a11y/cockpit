using Cockpit.Domain.Import;

namespace Cockpit.Domain.Tests.Import;

/// <summary>Nature d'un mail et tickets cités (décision A57).</summary>
public class NaturesMailTests
{
    private static ContenuImporte Mail(string objet, string corps, string de = "x@client.example") =>
        new() { Source = TypeSource.Mail, Objet = objet, Corps = corps, De = new Adresse("", de) };

    [Theory]
    [InlineData("Point", "Bonjour, pouvez-vous nous envoyer le planning avant jeudi ?", NatureMail.Demande)]
    [InlineData("Point", "Merci de valider la recette avant le 12.", NatureMail.Demande)]
    [InlineData("Facture", "Quand sera livrée la nouvelle version ?", NatureMail.Question)]
    [InlineData("Facture", "Est-ce que le lot 2 est inclus", NatureMail.Question)]
    [InlineData("RE: Point", "Voici le planning demandé en pièce jointe.", NatureMail.Reponse)]
    [InlineData("Point", "Merci beaucoup, bien reçu.", NatureMail.Remerciement)]
    [InlineData("Point", "Le serveur sera redémarré cette nuit.", NatureMail.Information)]
    [InlineData("Devis AMS lot 3", "Veuillez trouver le devis.", NatureMail.Devis)]
    [InlineData("PV de recette signé", "Voir pièce jointe.", NatureMail.Pv)]
    [InlineData("Livraison en production", "C'est fait.", NatureMail.Livraison)]
    [InlineData("Invitation : comité de pilotage", "Rendez-vous lundi.", NatureMail.Reunion)]
    public void Reconnait_la_nature_d_un_mail(string objet, string corps, NatureMail attendue) =>
        Assert.Equal(attendue, NaturesMail.Analyser(Mail(objet, corps), Sens.Recu).Nature);

    [Fact]
    public void Ne_juge_que_le_message_du_jour_pas_l_historique_cite()
    {
        var corps = "Merci, bien reçu.\n\nLe 12/11/2026, Léa a écrit :\n> Pouvez-vous nous envoyer le planning ?";

        Assert.Equal(NatureMail.Remerciement, NaturesMail.Analyser(Mail("RE: Planning", corps), Sens.Recu).Nature);
    }

    [Fact]
    public void Reconnait_une_notification_jira_et_ses_tickets()
    {
        var jira = Mail("[JIRA] (AMS-214) Passage à Livré en prod", "AMS-214 passe à Livré en prod. Voir aussi ACF-9.", "jira@aidimpact.atlassian.net");

        var analyse = NaturesMail.Analyser(jira, Sens.Recu);

        Assert.Equal(NatureMail.NotificationJira, analyse.Nature);
        Assert.Equal(["AMS-214", "ACF-9"], analyse.Tickets);
        Assert.Equal(["AMS", "ACF"], NaturesMail.Prefixes(analyse.Tickets));
        Assert.True(NaturesMail.EstNotificationJira(jira));
        Assert.False(NaturesMail.EstNotificationJira(Mail("Point", "ticket AMS-1")));
    }

    [Fact]
    public void Une_reponse_automatique_ou_une_reunion_gardent_leur_nature()
    {
        Assert.Equal(NatureMail.ReponseAutomatique, NaturesMail.Analyser(Mail("Absence", "Je suis absent.") with { ReponseAutomatique = true }, Sens.Recu).Nature);
        Assert.Equal(NatureMail.Reunion, NaturesMail.Analyser(new ContenuImporte { Source = TypeSource.Calendrier, Objet = "Point" }, Sens.Recu).Nature);
        Assert.True(NaturesMail.Analyser(Mail("Point", "Pouvez-vous valider ?"), Sens.Recu).AppelleUneAction);
        Assert.False(NaturesMail.Analyser(Mail("Point", "Le serveur sera redémarré."), Sens.Recu).AppelleUneAction);
    }

    [Fact]
    public void Les_domaines_publics_et_le_votre_ne_sont_jamais_appris()
    {
        Assert.Equal(["acf.org", "hanswilsdorf.ch"], DomainesClients.Extraire("a@ACF.org, Nom <b@hanswilsdorf.ch>; encore a@acf.org"));
        Assert.False(DomainesClients.EstApprenable("gmail.com", []));
        Assert.False(DomainesClients.EstApprenable("aidimpact.com", ["aidimpact.com"]));
        Assert.True(DomainesClients.EstApprenable("acf.org", ["aidimpact.com"]));
    }
}
