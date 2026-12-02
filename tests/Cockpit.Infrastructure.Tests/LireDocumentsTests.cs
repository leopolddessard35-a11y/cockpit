using System.IO.Compression;
using System.Text;
using Cockpit.Application.Ports;
using Cockpit.Domain.Import;
using Cockpit.Infrastructure.Lecture;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Cockpit.Infrastructure.Tests;

/// <summary>Lecture des devis et PV Word et PDF, fabriqués ici (aucun document réel n'est versionné).</summary>
public class LireDocumentsTests
{
    private static byte[] Docx(params string[] paragraphes)
    {
        using var flux = new MemoryStream();
        using (var zip = new ZipArchive(flux, ZipArchiveMode.Create, leaveOpen: true))
        {
            var corps = string.Concat(paragraphes.Select(p => $"<w:p><w:r><w:t xml:space=\"preserve\">{System.Security.SecurityElement.Escape(p)}</w:t></w:r></w:p>"));
            using var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open(), Encoding.UTF8);
            w.Write($"<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>{corps}</w:body></w:document>");
        }

        return flux.ToArray();
    }

    private static byte[] Pdf(params string[] lignes)
    {
        var builder = new PdfDocumentBuilder();
        var police = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        for (var i = 0; i < lignes.Length; i++)
        {
            page.AddText(lignes[i], 11, new PdfPoint(50, 780 - i * 20), police);
        }

        return builder.Build();
    }

    [Fact]
    public async Task Lit_le_texte_d_un_devis_word()
    {
        var octets = Docx("DEVIS N° D-2026-014", "Objet : Évolutions 2027-1", "Total : 9 jours");

        var lecture = await new LecteurFichiers().LireAsync("devis-RSF.docx", octets);

        var contenu = Assert.Single(lecture.Contenus);
        Assert.Equal(TypeSource.Document, contenu.Source);
        Assert.Contains("DEVIS N° D-2026-014", contenu.Corps, StringComparison.Ordinal);
        Assert.Contains("Évolutions 2027-1", contenu.Corps, StringComparison.Ordinal);
        Assert.Equal(octets, lecture.Original);   // l'original reste intact
    }

    [Fact]
    public async Task Lit_le_texte_d_un_pv_pdf_ligne_par_ligne()
    {
        var octets = Pdf("PROCES-VERBAL DE RECETTE N PV-2026-031", "Reference devis : D-2026-014", "Signe le 01/12/2026");

        var lecture = await new LecteurFichiers().LireAsync("PV lot 2.pdf", octets);

        var corps = Assert.Single(lecture.Contenus).Corps;
        Assert.Contains("Reference devis : D-2026-014", corps, StringComparison.Ordinal);
        Assert.Contains("Signe le 01/12/2026", corps, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Explique_quoi_faire_d_un_pdf_sans_texte()
    {
        var builder = new PdfDocumentBuilder();
        builder.AddPage(PageSize.A4);

        var erreur = await Assert.ThrowsAsync<LectureImpossibleException>(() => new LecteurFichiers().LireAsync("scan.pdf", builder.Build()));

        Assert.Contains("PDF scanné", erreur.Message, StringComparison.Ordinal);
        Assert.Contains("capture", erreur.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuse_un_faux_word_sans_planter()
    {
        var erreur = await Assert.ThrowsAsync<LectureImpossibleException>(() => new LecteurFichiers().LireAsync("devis.docx", Encoding.UTF8.GetBytes("pas un zip")));

        Assert.Contains("devis.docx", erreur.Message, StringComparison.Ordinal);
    }
}
