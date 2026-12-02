using Cockpit.Domain.Livraisons;

namespace Cockpit.Domain.Tests.Livraisons;

/// <summary>Textes types de devis et de PV normés ; les motifs sont génériques, à caler sur les vrais modèles (décision A50).</summary>
public class AnalyseDocumentTests
{
    private const string Devis = """
        DEVIS N° D-2026-014
        Date : 24/11/2026
        Client : Reporters sans frontières
        Objet : Évolutions AidPortfolio – lot 2027-1
        Désignation          Jours
        Suivi des partenaires   5 jours
        Export des engagements  4 jours
        Total : 9 jours
        Montant total HT : 7 650,00 €
        Bon pour accord – signé le 26/11/2026
        """;

    private const string Pv = """
        PROCÈS-VERBAL DE RECETTE N° PV-2026-031
        Projet : AidPortfolio RSF
        Référence devis : D-2026-014
        Objet : Livraison lot 2 – Évolutions 2027-1
        Date de livraison : 27/11/2026
        Le client déclare la livraison conforme.
        Signé le 01/12/2026
        """;

    [Fact]
    public void Lit_un_devis_numero_date_jours_montant_et_signature()
    {
        var d = AnalyseDocument.Analyser(Devis, "devis-RSF.docx");

        Assert.Equal(GenreDocument.Devis, d.Genre);
        Assert.Equal("D-2026-014", d.Numero);
        Assert.Equal("Évolutions AidPortfolio – lot 2027-1", d.Objet);
        Assert.Equal(new DateOnly(2026, 11, 24), d.Date);
        Assert.Equal(9m, d.Jours);
        Assert.Equal(7650m, d.MontantEuros);
        Assert.True(d.Signe);
        Assert.Equal(new DateOnly(2026, 11, 26), d.DateSignature);
        Assert.Empty(d.NumerosDevisCites);
    }

    [Fact]
    public void Lit_un_pv_son_numero_son_type_le_devis_cite_et_sa_signature()
    {
        var d = AnalyseDocument.Analyser(Pv, "PV recette lot 2.pdf");

        Assert.Equal(GenreDocument.Pv, d.Genre);
        Assert.Equal("PV-2026-031", d.Numero);
        Assert.Equal(TypePv.Recette, d.TypePv);
        Assert.Equal(["D-2026-014"], d.NumerosDevisCites);
        Assert.Equal(new DateOnly(2026, 12, 1), d.DateSignature);
        Assert.True(d.Signe);
        Assert.Equal(new DateOnly(2026, 11, 27), d.Date);   // la première date qui n'est pas la signature
    }

    [Fact]
    public void Reconnait_un_pv_de_mep()
    {
        var d = AnalyseDocument.Analyser("PV de mise en production n° PV-2026-040\nObjet : MEP PIFI lot 2026-2", "pv.docx");

        Assert.Equal(TypePv.Mep, d.TypePv);
        Assert.False(d.Signe);
        Assert.Null(d.DateSignature);
    }

    [Fact]
    public void Laisse_vide_ce_qu_il_ne_reconnait_pas_sans_rien_deviner()
    {
        var d = AnalyseDocument.Analyser("Compte rendu de la réunion du 12/11/2026. Rien de contractuel ici.", "notes.docx");

        Assert.Equal(GenreDocument.Inconnu, d.Genre);
        Assert.Null(d.Numero);
        Assert.Null(d.Jours);
        Assert.Null(d.MontantEuros);
    }

    [Fact]
    public void Ne_prend_pas_une_date_pour_un_numero_de_devis()
    {
        var d = AnalyseDocument.Analyser("Devis du 24/11/2026\nObjet : Test\nTotal : 3 jours", "devis.docx");

        Assert.Equal(GenreDocument.Devis, d.Genre);
        Assert.Null(d.Numero);
    }

    [Fact]
    public void Un_pv_n_est_pas_pris_pour_un_devis_parce_qu_il_cite_un_devis()
    {
        Assert.Equal(GenreDocument.Pv, AnalyseDocument.Analyser(Pv, "document.pdf").Genre);
    }

    private static readonly Guid Projet = Guid.NewGuid();

    private static LivrableConnu L(string libelle, string? devis = null) => new(Guid.NewGuid(), Projet, "RSF", libelle, devis);

    [Fact]
    public void Rattache_le_pv_a_la_livraison_dont_le_devis_est_cite()
    {
        var cible = L("Livraison lot 2", "D-2026-014");
        var autre = L("Livraison lot 9", "D-2026-099");

        var trouve = RapprochementPv.Trouver(AnalyseDocument.Analyser(Pv, "pv.pdf"), Pv, [autre, cible]);

        Assert.Equal(cible.JalonId, trouve?.JalonId);
    }

    [Fact]
    public void Rattache_le_pv_par_les_mots_de_son_objet_quand_il_ne_cite_pas_de_devis()
    {
        var sansDevis = Pv.Replace("Référence devis : D-2026-014\n", "");
        var cible = L("Livraison Évolutions 2027-1");
        var autre = L("Livraison reprise des contrats");

        var trouve = RapprochementPv.Trouver(AnalyseDocument.Analyser(sansDevis, "pv.pdf"), sansDevis, [autre, cible]);

        Assert.Equal(cible.JalonId, trouve?.JalonId);
    }

    [Fact]
    public void Ne_choisit_pas_quand_plusieurs_livraisons_se_valent_ou_qu_aucune_ne_correspond()
    {
        var a = L("Livraison Évolutions 2027-1");
        var b = L("Livraison Évolutions 2027-1 bis");
        var doc = AnalyseDocument.Analyser(Pv.Replace("Référence devis : D-2026-014\n", ""), "pv.pdf");

        Assert.Null(RapprochementPv.Trouver(doc, Pv, [a, b]));
        Assert.Null(RapprochementPv.Trouver(doc, Pv, [L("Livraison tout autre sujet")]));
    }
}
