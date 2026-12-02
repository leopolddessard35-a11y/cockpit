using System.IO.Compression;
using System.Text;
using Cockpit.Domain.Import;
using Cockpit.Domain.Projets;

namespace Cockpit.Application.Tests.Import;

/// <summary>Devis et PV déposés : le devis est enregistré, le PV est relié à sa livraison par le devis qu'il cite (décision A50).</summary>
public sealed class DocumentsContractuelsTests : IDisposable
{
    private readonly Banc _banc = new();

    public void Dispose() => _banc.Dispose();

    private static byte[] Docx(params string[] paragraphes)
    {
        using var flux = new MemoryStream();
        using (var zip = new ZipArchive(flux, ZipArchiveMode.Create, leaveOpen: true))
        {
            var corps = string.Concat(paragraphes.Select(p => $"<w:p><w:r><w:t xml:space=\"preserve\">{System.Security.SecurityElement.Escape(p)}</w:t></w:r></w:p>"));
            using var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open(), Encoding.UTF8);
            w.Write($"<?xml version=\"1.0\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>{corps}</w:body></w:document>");
        }

        return flux.ToArray();
    }

    private async Task<ElementBoite> Deposer(string nom, params string[] lignes)
    {
        await _banc.Import.ImporterFichierAsync(nom, Docx(lignes));
        return _banc.Boite.AValider().Last();
    }

    private Jalon Livraison() =>
        _banc.Base.Entrepot.Lister<Jalon>().Single();

    [Fact]
    public async Task Enregistre_un_devis_lu_puis_relie_le_pv_signe_a_sa_livraison_par_le_numero_du_devis()
    {
        var jalon = new Jalon { ProjetId = _banc.Portail.Id, Libelle = "Livraison lot 2", Date = new DateOnly(2026, 11, 27) };
        _banc.Base.Entrepot.Enregistrer(jalon);

        var devis = await Deposer("devis-DC-07.docx", "DEVIS N° D-2026-014", "Date : 24/11/2026", "Objet : Évolutions DC-07 lot 2", "Total : 9 jours", "Montant total HT : 7 650,00 €");
        Assert.Equal(TypeSource.Document, Assert.Single(_banc.Boite.AValider()).Contenu.Source);
        var action = Assert.Single(devis.Actions);
        Assert.Equal(TypeAction.EnregistrerDevis, action.Type);
        Assert.Contains("n° D-2026-014 (9 j)", action.Libelle, StringComparison.Ordinal);
        _banc.Boite.Valider(devis.Id, _banc.Portail.Id);

        var enregistre = Assert.Single(_banc.Base.Entrepot.Lister<Avenant>());
        Assert.Equal("D-2026-014", enregistre.Numero);
        Assert.Equal(9, enregistre.Jours);
        Assert.Equal(7650, enregistre.MontantEuros);
        Assert.Equal(NatureAvenant.Devis, enregistre.Nature);
        Assert.NotNull(enregistre.Fichier);
        Assert.Contains(enregistre.Fichier, _banc.Base.Coffre.Lister());   // le devis d'origine est dans le coffre chiffré

        _banc.Base.Entrepot.Enregistrer(jalon with { DevisId = enregistre.Id });
        var pv = await Deposer("PV-lot2.docx", "PROCÈS-VERBAL DE RECETTE N° PV-2026-031", "Projet DC-07", "Référence devis : D-2026-014", "Objet : Livraison lot 2", "Signé le 01/12/2026");
        _banc.Boite.Valider(pv.Id, _banc.Portail.Id);

        var apres = Livraison();
        Assert.Equal(new DateOnly(2026, 12, 1), apres.PvSigneLe);
        Assert.Equal("PV-2026-031", apres.PvNumero);
        Assert.NotNull(apres.PvFichier);
        Assert.Equal(enregistre.Id, apres.DevisId);
    }

    [Fact]
    public async Task Un_pv_non_signe_est_marque_envoye_et_ouvre_l_attente_de_signature()
    {
        var jalon = new Jalon { ProjetId = _banc.Portail.Id, Libelle = "Livraison lot 2", Date = new DateOnly(2026, 11, 27) };
        _banc.Base.Entrepot.Enregistrer(jalon);
        var avenant = new Avenant { ProjetId = _banc.Portail.Id, Libelle = "Lot 2", Nature = NatureAvenant.Devis, Numero = "D-2026-014" };
        _banc.Base.Entrepot.Enregistrer(avenant);
        _banc.Base.Entrepot.Enregistrer(jalon with { DevisId = avenant.Id });

        var pv = await Deposer("PV-lot2.docx", "PROCÈS-VERBAL DE RECETTE N° PV-2026-031", "Projet DC-07", "Référence devis : D-2026-014", "Date de livraison : 27/11/2026");
        Assert.Contains("aucune signature lue", Assert.Single(pv.Actions).Libelle, StringComparison.Ordinal);
        _banc.Boite.Valider(pv.Id, _banc.Portail.Id);

        var apres = Livraison();
        Assert.NotNull(apres.PvEnvoyeLe);
        Assert.Null(apres.PvSigneLe);
        Assert.Contains(_banc.Base.Entrepot.Lister<Attente>(), a => a.JalonId == jalon.Id && !a.Close);
    }

    [Fact]
    public async Task N_enregistre_pas_deux_fois_le_meme_devis_et_annule_proprement()
    {
        var premier = await Deposer("devis-a.docx", "DEVIS N° D-2026-014", "DC-07", "Total : 9 jours");
        _banc.Boite.Valider(premier.Id, _banc.Portail.Id);
        var second = await Deposer("devis-b.docx", "DEVIS N° D-2026-014", "DC-07", "Total : 10 jours");
        _banc.Boite.Valider(second.Id, _banc.Portail.Id);

        Assert.Equal(10, Assert.Single(_banc.Base.Entrepot.Lister<Avenant>()).Jours);   // mis à jour, pas dupliqué

        _banc.Boite.AnnulerDernier();
        Assert.Equal(9, Assert.Single(_banc.Base.Entrepot.Lister<Avenant>()).Jours);
    }

    [Fact]
    public async Task Un_pv_sans_livraison_reconnue_est_archive_sans_rien_deviner()
    {
        var pv = await Deposer("PV-inconnu.docx", "PROCÈS-VERBAL DE RECETTE N° PV-2026-099", "Projet DC-07", "Objet : Tout autre sujet");

        var action = Assert.Single(pv.Actions);
        Assert.Equal(TypeAction.Archiver, action.Type);
        Assert.Contains("aucune livraison reconnue", action.Libelle, StringComparison.Ordinal);
    }
}
