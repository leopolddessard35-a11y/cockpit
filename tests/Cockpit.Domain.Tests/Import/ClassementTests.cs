using Cockpit.Domain.Import;

namespace Cockpit.Domain.Tests.Import;

/// <summary>
/// Proposition de projet (CDC §3) : fil déjà classé, règles apprises, domaine du client, mots-clés.
/// L'application propose, l'utilisateur valide.
/// </summary>
public class ClassementTests
{
    private static readonly Guid Portail = Guid.NewGuid();
    private static readonly Guid Commandes = Guid.NewGuid();
    private static readonly Guid Chantiers = Guid.NewGuid();

    private static readonly IReadOnlyList<ProjetClassable> Projets =
    [
        new(Portail, "Portail Fournisseurs", ["cordier-logistique.example"], ["facturation", "DC-07"]),
        new(Commandes, "Gestion des commandes", ["maison-verdier.example"], ["v2.3", "avoirs"]),
        new(Chantiers, "Suivi de chantiers", ["bati-sud.example"], ["comité"]),
    ];

    private static readonly ContexteClassement Contexte = new()
    {
        AdressesUtilisateur = ["leopold@cabinet-conseil.example"],
        Projets = Projets,
    };

    private static ContenuImporte Recu(string de, string objet, string corps = "") => new()
    {
        Source = TypeSource.Mail,
        De = new Adresse("", de),
        A = [new Adresse("Léopold", "leopold@cabinet-conseil.example")],
        Objet = objet,
        Corps = corps,
        Date = new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero),
    };

    [Fact]
    public void Distingue_un_mail_envoye_d_un_mail_recu()
    {
        var envoye = Recu("Leopold@Cabinet-Conseil.example", "Point") with { A = [new Adresse("", "ines@labo.example")] };

        Assert.Equal(Sens.Envoye, Classement.DeterminerSens(envoye, Contexte.AdressesUtilisateur));
        Assert.Equal(Sens.Recu, Classement.DeterminerSens(Recu("ines@labo.example", "Point"), Contexte.AdressesUtilisateur));
    }

    [Fact]
    public void Propose_le_projet_du_client_d_apres_le_domaine_de_l_expediteur()
    {
        var p = Classement.Proposer(Recu("helene.brun@cordier-logistique.example", "Question"), Contexte);

        Assert.Equal(Portail, p.ProjetId);
        Assert.Equal("Expéditeur du domaine cordier-logistique.example, client de « Portail Fournisseurs ».", p.Raison);
    }

    [Fact]
    public void Utilise_les_destinataires_pour_un_mail_envoye()
    {
        var envoye = new ContenuImporte
        {
            Source = TypeSource.Mail,
            De = new Adresse("Léopold", "leopold@cabinet-conseil.example"),
            A = [new Adresse("", "julien.fabre@maison-verdier.example")],
            Objet = "Compte rendu de recette",
            Date = DateTimeOffset.UnixEpoch,
        };

        Assert.Equal(Commandes, Classement.Proposer(envoye, Contexte).ProjetId);
    }

    [Fact]
    public void Privilegie_le_projet_du_fil_deja_classe()
    {
        var contexte = Contexte with { ProjetDuFil = Chantiers };

        var p = Classement.Proposer(Recu("helene.brun@cordier-logistique.example", "RE: Comité"), contexte);

        Assert.Equal(Chantiers, p.ProjetId);
        Assert.Equal("Même fil qu'un échange déjà classé dans « Suivi de chantiers ».", p.Raison);
    }

    [Fact]
    public void Applique_une_regle_apprise_avant_le_domaine_du_client()
    {
        // L'utilisateur a corrigé : les mails de Julien vont sur « Portail Fournisseurs ».
        var contexte = Contexte with
        {
            Regles = [new RegleClassement(Guid.NewGuid(), TypeCondition.Expediteur, "julien.fabre@maison-verdier.example", Portail)],
        };

        var p = Classement.Proposer(Recu("Julien.Fabre@maison-verdier.example", "Question"), contexte);

        Assert.Equal(Portail, p.ProjetId);
        Assert.Equal("Règle : expéditeur julien.fabre@maison-verdier.example → « Portail Fournisseurs ».", p.Raison);
    }

    [Fact]
    public void Departage_par_mots_cles_quand_un_client_a_plusieurs_projets()
    {
        var bis = Guid.NewGuid();
        var contexte = Contexte with
        {
            Projets = [.. Projets, new ProjetClassable(bis, "Portail – Achats", ["cordier-logistique.example"], ["achats"])],
        };

        var p = Classement.Proposer(Recu("helene.brun@cordier-logistique.example", "Écran achats", "Le module achats bloque."), contexte);

        Assert.Equal(bis, p.ProjetId);
    }

    [Fact]
    public void Propose_par_mot_cle_si_le_domaine_est_inconnu()
    {
        var p = Classement.Proposer(Recu("inconnu@gmail.example", "Avancement", "Où en est la DC-07 ?"), Contexte);

        Assert.Equal(Portail, p.ProjetId);
        Assert.Equal("Mot-clé « DC-07 » associé à « Portail Fournisseurs ».", p.Raison);
    }

    [Fact]
    public void Ne_propose_rien_quand_rien_ne_correspond()
    {
        var p = Classement.Proposer(Recu("newsletter@outil.example", "Nouveautés"), Contexte);

        Assert.Null(p.ProjetId);
        Assert.Equal("Aucun projet reconnu : choisir le projet dans la liste.", p.Raison);
    }

    [Fact]
    public void Ignore_les_domaines_internes_pour_proposer_un_projet()
    {
        var interne = Recu("collegue@cabinet-conseil.example", "Info");

        Assert.Null(Classement.Proposer(interne, Contexte).ProjetId);
    }

    [Fact]
    public void Ne_confond_pas_un_mot_cle_avec_un_fragment_de_mot()
    {
        // « avoirs » ne doit pas être trouvé dans « savoirs ».
        var p = Classement.Proposer(Recu("x@inconnu.example", "Partage des savoirs"), Contexte);

        Assert.Null(p.ProjetId);
    }
}
