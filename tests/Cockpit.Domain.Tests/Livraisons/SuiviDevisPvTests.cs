using Cockpit.Domain.Import;
using Cockpit.Domain.Livraisons;

namespace Cockpit.Domain.Tests.Livraisons;

/// <summary>Initialisation des devis et des PV depuis le fichier de suivi partagé (décision A53), sur des données inventées.</summary>
public class SuiviDevisPvTests
{
    private static readonly string[] EnteteDevis = ["ID", "Organisation", "Référence", "Référent", "Commentaires", "Montant (HT)", "Nombre de tranches", "Statut", "N° facture 1", "N° facture 2"];
    private static readonly string[] EntetePv = ["Chrono PV \n(Procès Verbal)", "Client", "Date de livraison", "Date de signature", "Fin de VABF / Fin de VSR", "Statut", "Email", "Resp AI"];

    private static string[] Devis(int n, string org, string statut = "Cloturé", string montant = "1000", string comm = "", string facture = "", int an = 2026) =>
        [n.ToString(), org, $"CO-{an}-{n}", "Moi", comm, montant, "", statut, facture, ""];

    private static string[] Pv(string chrono, string client, string livraison, string libelle, string statut = "Signé", string signature = "") =>
        [chrono, client, livraison, signature, libelle, statut, "x@y.example", "Moi"];

    private static PlanSuivi Plan(string[][] devis, string[][] pv, IReadOnlyList<ProjetPresent>? projets = null, DateOnly? depuis = null,
        params string[] devisPresents) =>
        SuiviDevisPv.Planifier(new Tableau(EnteteDevis, devis), new Tableau(EntetePv, pv), projets ?? [], depuis ?? new DateOnly(2024, 8, 1),
            devisPresents.ToHashSet(StringComparer.OrdinalIgnoreCase), new HashSet<string>());

    [Fact]
    public void Repere_les_deux_feuilles_par_leurs_en_tetes()
    {
        var autre = new Tableau(["Client", "Nb de licences"], []);

        var trouve = SuiviDevisPv.Reconnaitre([autre, new Tableau(EntetePv, []), new Tableau(EnteteDevis, [])]);

        Assert.NotNull(trouve);
        Assert.Equal(EnteteDevis, trouve.Value.Devis.Colonnes);
        Assert.Null(SuiviDevisPv.Reconnaitre([autre]));
    }

    [Fact]
    public void Ne_reprend_que_les_clients_de_l_utilisateur()
    {
        var plan = Plan(
            [Devis(3039, "ACF - PIFi - Lot 2.2 2026"), Devis(3046, "Raoul Follereau - Enveloppe 3 jours"), Devis(3011, "AidImpact_ACF_AMS_Flux_Contrats")],
            [Pv("PV-2026-051", "FHW", "2026-11-17", "Livraison PROD Evol - CO-2026-3043"), Pv("PV-2026-049", "FCM", "2026-11-02", "Livraison évolutions")]);

        Assert.Equal(["CO-2026-3039", "CO-2026-3011"], plan.Devis.Select(d => d.Numero));
        Assert.Equal("PV-2026-051", Assert.Single(plan.Pv).Numero);
        Assert.Equal(2, plan.AutresClients);
    }

    [Theory]
    [InlineData("ACF AMS-Devis hebergement", "ACF")]
    [InlineData("AMS - Flux opportunités", "ACF")]            // le module seul désigne ACF
    [InlineData("Contrat maintenance AGRONUTRITION", "Agronutrition")]
    [InlineData("WIndler - Maintenance", "Windler")]
    [InlineData("FHW Web - SSO", "FHW")]
    [InlineData("Fondation Hans Wilsdorf - Offre", "FHW")]
    [InlineData("Hosting GARDP", "GARDP")]
    [InlineData("RSF PAckage de jours 2025", "RSF")]
    public void Rattache_chaque_ligne_au_bon_projet(string organisation, string projet)
    {
        var plan = Plan([Devis(3000, organisation)], []);

        Assert.Equal(projet, Assert.Single(plan.Devis).Cible.NomProjet);
    }

    [Fact]
    public void Une_ligne_qui_nomme_deux_clients_n_est_pas_reprise()
    {
        var plan = Plan([Devis(3000, "ACF et RSF - atelier commun")], []);

        Assert.Empty(plan.Devis);
        Assert.Equal(1, plan.AutresClients);
    }

    [Fact]
    public void Cree_les_projets_manquants_et_se_rattache_a_ceux_qui_existent()
    {
        var acf = Guid.NewGuid();
        var existants = new[] { new ProjetPresent(acf, "ACF", "Action contre la Faim", ["AMS", "PIFI"], []) };

        var plan = Plan([Devis(3039, "ACF - PIFi"), Devis(3036, "FAGI - Mise à jour du formulaire")], [], existants);

        Assert.Equal(acf, plan.Devis.Single(d => d.Numero == "CO-2026-3039").Cible.ProjetId);
        var fagi = plan.Devis.Single(d => d.Numero == "CO-2026-3036").Cible;
        Assert.Null(fagi.ProjetId);
        Assert.Equal("FAGI", Assert.Single(plan.ProjetsACreer).NomProjet);
    }

    [Fact]
    public void Retrouve_un_projet_existant_par_le_nom_de_son_client_ou_un_mot_cle()
    {
        var p = Guid.NewGuid();
        var existants = new[] { new ProjetPresent(p, "Portail", "Fondation Hans Wilsdorf", [], []) };

        var plan = Plan([Devis(3000, "FHW - Évolution")], [], existants);

        Assert.Equal(p, Assert.Single(plan.Devis).Cible.ProjetId);
        Assert.Empty(plan.ProjetsACreer);
    }

    [Fact]
    public void Ecarte_les_devis_annules_ou_perdus_et_ceux_deja_presents()
    {
        var plan = Plan(
            [Devis(3001, "ACF - A", statut: "Annulé"), Devis(3002, "ACF - B", statut: "Perdu"), Devis(3003, "ACF - C"), Devis(3004, "ACF - D")],
            [], devisPresents: "CO-2026-3003");

        Assert.Equal(["CO-2026-3004"], plan.Devis.Select(d => d.Numero));
        Assert.Equal((2, 1), (plan.DevisAnnulesOuPerdus, plan.DevisDejaPresents));
    }

    [Fact]
    public void Un_devis_est_signe_s_il_est_cloture_en_cours_ou_porte_la_mention()
    {
        var plan = Plan(
            [Devis(3001, "ACF - A", "Cloturé"), Devis(3002, "ACF - B", "En cours"), Devis(3003, "ACF - C", "", comm: "BDC reçu"),
             Devis(3004, "ACF - D", "", comm: "Devis envoyé")], []);

        Assert.Equal([true, true, true, false], plan.Devis.Select(d => d.Signe));
    }

    [Fact]
    public void Ne_remonte_pas_avant_la_date_de_depart()
    {
        // Calibrage : une facture de juillet 2024 pour le devis 2709 fixe le seuil ; tout numéro supérieur est postérieur.
        var plan = Plan(
            [Devis(2709, "FHW - Formation", facture: "24-07-098", an: 2024), Devis(2717, "IECD - Lot 1", facture: "24-12-179", an: 2024),
             Devis(2600, "ACF - Ancien", an: 2024), Devis(2500, "ACF - Très ancien", an: 2023), Devis(2776, "GARDP - Maintenance", an: 2024), Devis(2842, "ACF - AMS", an: 2025)],
            [Pv("PV-2024-010", "ACF", "2024-07-20", "Livraison avant"), Pv("PV-2024-017", "ACF", "2024-09-05", "livraison sprint 0 AMS")]);

        Assert.Equal(["CO-2024-2717", "CO-2024-2776", "CO-2025-2842"], plan.Devis.Select(d => d.Numero).OrderBy(n => n));
        Assert.Equal(3, plan.DevisAvantLaDate);
        Assert.Equal("PV-2024-017", Assert.Single(plan.Pv).Numero);
        Assert.Equal(1, plan.PvAvantLaDate);
        Assert.Equal(2709, plan.IdSeuil);
    }

    [Fact]
    public void Lit_le_pv_son_module_son_type_et_le_devis_qu_il_cite()
    {
        var plan = Plan([], [
            Pv("PV-1", "ACF (AMS)", "2025-07-01", "Livraison finale en production POLARIS AMS", "Envoyé"),
            Pv("PV-2", "ACF", "2026-04-09", "Livraison LOT 1 Evols - PIFI", "Signé", "2026-04-20"),
            Pv("PV-3", "FAGI", "2026-11-12", "Livraison PROD Evol - CO-2026-3036", "A envoyer"),
            Pv("PV-4", "RSF", "2026-11-12", "Annulé ici", "Annulé")]);

        var pv = plan.Pv.ToDictionary(p => p.Numero);
        Assert.Equal(("AMS", TypePv.Mep), (pv["PV-1"].Module, pv["PV-1"].Type));
        Assert.Equal(("PIFI", TypePv.Recette, new DateOnly(2026, 4, 20)), (pv["PV-2"].Module, pv["PV-2"].Type, pv["PV-2"].Signature!.Value));
        Assert.Equal(("CO-2026-3036", TypePv.Mep), (pv["PV-3"].NumeroDevis, pv["PV-3"].Type));
        Assert.False(pv.ContainsKey("PV-4"));
        Assert.Equal(1, plan.PvAnnules);
    }

    [Fact]
    public void Un_domaine_cite_chez_plusieurs_clients_n_est_le_domaine_d_aucun()
    {
        var entetePv = new[] { "Chrono PV", "Client", "Date de livraison", "Date de signature", "Fin de VABF / Fin de VSR", "Statut", "Email" };
        var pv = new Tableau(entetePv, [
            ["PV-1", "ACF", "2026-01-10", "", "Livraison", "Signé", "a@acf.org, moi@aidimpact.com"],
            ["PV-2", "RSF", "2026-01-11", "", "Livraison", "Signé", "b@rsf.org, moi@aidimpact.com"],
            ["PV-3", "RSF", "2026-01-12", "", "Livraison", "Signé", "c@rsf.org"]]);

        var plan = SuiviDevisPv.Planifier(new Tableau(EnteteDevis, []), pv, [], new DateOnly(2024, 8, 1), new HashSet<string>(), new HashSet<string>());

        Assert.Equal(["acf.org"], plan.DomainesParProjet["ACF"]);
        Assert.Equal(["rsf.org"], plan.DomainesParProjet["RSF"]);
    }
}
