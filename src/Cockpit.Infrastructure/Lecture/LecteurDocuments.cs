using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using UglyToad.PdfPig;

namespace Cockpit.Infrastructure.Lecture;

/// <summary>Texte des devis et PV (Word, PDF), lu sans Office ni réseau.</summary>
internal static class LecteurDocuments
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>Texte d'un .docx : un paragraphe par ligne, une cellule de tableau par ligne, dans l'ordre du document.</summary>
    public static string TexteDocx(byte[] octets)
    {
        using var zip = new ZipArchive(new MemoryStream(octets, writable: false), ZipArchiveMode.Read);
        var entree = zip.GetEntry("word/document.xml") ?? throw new InvalidDataException("word/document.xml absent.");
        using var flux = entree.Open();
        var corps = XDocument.Load(flux).Root?.Element(W + "body") ?? throw new InvalidDataException("corps du document absent.");
        var texte = new StringBuilder();
        foreach (var paragraphe in corps.Descendants(W + "p"))
        {
            var ligne = new StringBuilder();
            foreach (var n in paragraphe.Descendants())
            {
                if (n.Name == W + "t")
                {
                    ligne.Append(n.Value);
                }
                else if (n.Name == W + "tab")
                {
                    ligne.Append(' ');
                }
                else if (n.Name == W + "br")
                {
                    ligne.Append('\n');
                }
            }

            texte.AppendLine(ligne.ToString().TrimEnd());
        }

        return texte.ToString().Trim();
    }

    /// <summary>Texte d'un PDF, page par page. Vide pour un PDF scanné (une image).</summary>
    public static string TextePdf(byte[] octets)
    {
        using var pdf = PdfDocument.Open(octets);
        var texte = new StringBuilder();
        foreach (var page in pdf.GetPages())
        {
            // Une ligne par groupe de mots à la même hauteur, pour que « Total : 9 jours » reste sur une ligne.
            foreach (var ligne in page.GetWords().GroupBy(m => Math.Round(m.BoundingBox.Bottom / 3)).OrderByDescending(g => g.Key))
            {
                texte.AppendLine(string.Join(' ', ligne.OrderBy(m => m.BoundingBox.Left).Select(m => m.Text)));
            }
        }

        return texte.ToString().Trim();
    }
}
