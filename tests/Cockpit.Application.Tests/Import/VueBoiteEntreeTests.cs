using System.Text;
using Cockpit.Application.Import;

namespace Cockpit.Application.Tests.Import;

/// <summary>Ce que la boîte d'entrée affiche pour chaque élément (maquette « Boîte d'entrée »).</summary>
public sealed class VueBoiteEntreeTests : IDisposable
{
    private readonly Banc _banc = new();

    public void Dispose() => _banc.Dispose();

    private VueBoite Vue() => VueBoiteEntree.Construire(_banc.Base.Entrepot, _banc.Boite, _banc.Base.Horloge);

    [Fact]
    public async Task Decrit_un_mail_recu_avec_sa_proposition_et_ses_actions()
    {
        await _banc.ImporterEml("dc07.eml", Banc.Mail("dc07@x", "Hélène Brun <helene.brun@cordier-logistique.example>", Banc.Moi,
            "TR: Demande de changement DC-07", "Pouvez-vous chiffrer avant le 03/12 ?"));

        var vue = Vue();
        var e = Assert.Single(vue.Elements);

        Assert.Equal("Mail reçu", e.Type);
        Assert.Equal("Hélène Brun · cordier-logistique.example", e.De);
        Assert.Equal("2026-11-30", e.Date);
        Assert.Equal("« Pouvez-vous chiffrer avant le 03/12 ? »", e.Extrait);
        Assert.Equal(_banc.Portail.Id.ToString(), e.ProjetPropose);
        Assert.Equal("Expéditeur du domaine cordier-logistique.example, client de « Portail Fournisseurs ».", e.Raison);
        Assert.Equal("Créer la tâche « Traiter : Pouvez-vous chiffrer avant le 03/12 ? » pour le 03/12", Assert.Single(e.Actions).Libelle);
        Assert.Equal(["Gestion des commandes", "Portail Fournisseurs"], vue.Projets.Select(p => p.Nom));
    }

    [Fact]
    public async Task Decrit_un_mail_envoye_avec_la_case_d_attente()
    {
        await _banc.ImporterEml("envoye.eml", Banc.Mail("lot3@x", Banc.Moi, "Inès Combes <ines.combes@maison-verdier.example>",
            "Demande de validation du lot 3", "Merci de confirmer avant le 07/12 la liste des produits du lot 3."));

        var e = Assert.Single(Vue().Elements);

        Assert.Equal("Mail envoyé", e.Type);
        Assert.Equal("À Inès Combes · maison-verdier.example", e.De);
        Assert.True(e.EstEnvoye);
        Assert.True(e.AttenteProposee);
        Assert.Equal("une demande a été détectée", e.IndiceAttente);
    }

    [Fact]
    public async Task Resume_un_export_de_tickets()
    {
        await _banc.Import.ImporterFichierAsync("export_tickets_portail.csv", Encoding.UTF8.GetBytes("numéro;titre;statut\n1;Ticket;ouvert\n2;Autre;fermé\n"));

        var e = Assert.Single(Vue().Elements);

        Assert.Equal("Tableur", e.Type);
        Assert.Equal("Fichier CSV · 2 lignes", e.De);
        Assert.Equal("2 tickets repérés, dont 1 à faire et 0 en attente du client (colonnes : numéro, titre, statut).", e.Extrait);
        Assert.Null(e.ProjetPropose);
    }
}
