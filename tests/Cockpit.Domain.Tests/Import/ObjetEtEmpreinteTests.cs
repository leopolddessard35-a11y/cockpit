using Cockpit.Domain.Import;

namespace Cockpit.Domain.Tests.Import;

/// <summary>Déduplication (CDC §3) et rattachement des fils (CDC §7).</summary>
public class ObjetEtEmpreinteTests
{
    [Theory]
    [InlineData("RE: Compte rendu comité 24/11", "Compte rendu comité 24/11")]
    [InlineData("TR: Demande de changement DC-07 – impact budget", "Demande de changement DC-07 – impact budget")]
    [InlineData("RE : TR : Re: Spécification lot 3", "Spécification lot 3")]
    [InlineData("Fwd: FW: AW: WG: Point hebdo", "Point hebdo")]
    [InlineData("RE[2]: Point hebdo", "Point hebdo")]
    [InlineData("  Réponse:  Retour   sur la maquette ", "Réponse: Retour sur la maquette")]
    [InlineData("REX : retour d'expérience", "REX : retour d'expérience")]
    [InlineData("", "")]
    public void Nettoie_l_objet_des_prefixes_de_reponse_et_de_transfert(string brut, string attendu)
    {
        Assert.Equal(attendu, Objet.Nettoyer(brut));
    }

    [Fact]
    public void Compare_les_objets_sans_tenir_compte_de_la_casse_ni_des_accents()
    {
        Assert.Equal(Objet.Cle("RE: Spécification LOT 3"), Objet.Cle("spécification lot 3"));
        Assert.Equal(Objet.Cle("TR: Echeance"), Objet.Cle("Échéance"));
    }

    [Fact]
    public void Reconnait_un_mail_par_son_identifiant_de_message_quel_que_soit_le_format()
    {
        // Le même mail importé en .msg puis en .eml porte le même Message-ID.
        Assert.Equal(Empreinte.DepuisMessageId("<ABC123@mail.example>"), Empreinte.DepuisMessageId(" abc123@MAIL.example "));
        Assert.StartsWith("mid:", Empreinte.DepuisMessageId("<x@y>"));
    }

    [Fact]
    public void Calcule_une_empreinte_stable_a_partir_du_contenu_sans_identifiant()
    {
        var date = new DateTimeOffset(2026, 11, 30, 9, 12, 0, TimeSpan.FromHours(1));
        var a = Empreinte.DepuisContenu("helene.brun@cordier.example", date, "Objet", "Bonjour,\r\n\r\nMerci.  ");
        var b = Empreinte.DepuisContenu("Helene.Brun@Cordier.example", date.ToUniversalTime(), "Objet", "Bonjour,\n\nMerci.");
        var c = Empreinte.DepuisContenu("helene.brun@cordier.example", date, "Objet", "Bonjour,\n\nMerci beaucoup.");

        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.StartsWith("sha256:", a);
    }

    [Fact]
    public void Calcule_l_empreinte_d_un_fichier_a_partir_de_ses_octets()
    {
        var octets = "numéro;titre\n1;Ticket"u8.ToArray();

        Assert.Equal(Empreinte.DepuisOctets(octets), Empreinte.DepuisOctets(octets.ToArray()));
        Assert.NotEqual(Empreinte.DepuisOctets(octets), Empreinte.DepuisOctets([.. octets, 0x20]));
    }
}
