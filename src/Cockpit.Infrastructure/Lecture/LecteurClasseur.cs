using System.Globalization;
using Cockpit.Application.Ports;
using Cockpit.Domain.Import;
using ExcelDataReader;

namespace Cockpit.Infrastructure.Lecture;

/// <summary>Lit toutes les feuilles d'un .xlsx sur le poste (ExcelDataReader), sans envoi ni modification.</summary>
public sealed class LecteurClasseur : ILecteurClasseur
{
    static LecteurClasseur() => System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

    public IReadOnlyList<Tableau> LireFeuilles(byte[] octets)
    {
        ArgumentNullException.ThrowIfNull(octets);
        using var flux = new MemoryStream(octets, writable: false);
        using var lecteur = ExcelReaderFactory.CreateOpenXmlReader(flux);
        var feuilles = new List<Tableau>();
        do
        {
            List<string>? entete = null;
            var lignes = new List<IReadOnlyList<string>>();
            while (lecteur.Read())
            {
                if (entete is null)
                {
                    // Les classeurs partagés déclarent parfois 16 384 colonnes : on s'arrête à la dernière colonne de l'en-tête.
                    var brut = Enumerable.Range(0, lecteur.FieldCount).Select(i => Texte(lecteur.GetValue(i))).ToList();
                    var dernier = brut.FindLastIndex(c => c.Length > 0);
                    if (dernier < 0)
                    {
                        continue;
                    }

                    entete = brut.Take(dernier + 1).ToList();
                    continue;
                }

                var ligne = new string[entete.Count];
                var vide = true;
                for (var i = 0; i < ligne.Length && i < lecteur.FieldCount; i++)
                {
                    ligne[i] = Texte(lecteur.GetValue(i));
                    vide &= ligne[i].Length == 0;
                }

                if (!vide)
                {
                    lignes.Add(ligne.Select(c => c ?? "").ToList());
                }
            }

            if (entete is not null)
            {
                feuilles.Add(new Tableau(entete, lignes));
            }
        }
        while (lecteur.NextResult());
        return feuilles;
    }

    private static string Texte(object? v) => v switch
    {
        null => "",
        DateTime d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        var autre => autre.ToString()?.Trim() ?? "",
    };
}
