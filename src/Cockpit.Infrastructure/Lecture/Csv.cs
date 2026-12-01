using Cockpit.Domain.Import;

namespace Cockpit.Infrastructure.Lecture;

/// <summary>
/// Lecture CSV tolérante : séparateur détecté (point-virgule d'Excel en français, virgule, tabulation),
/// guillemets doublés, retours à la ligne dans un champ entre guillemets.
/// </summary>
internal static class Csv
{
    public static Tableau Lire(string texte)
    {
        var separateur = Detecter(texte);
        var lignes = new List<IReadOnlyList<string>>();
        var champ = new System.Text.StringBuilder();
        var ligne = new List<string>();
        var entreGuillemets = false;

        for (var i = 0; i < texte.Length; i++)
        {
            var c = texte[i];
            if (entreGuillemets)
            {
                if (c == '"' && i + 1 < texte.Length && texte[i + 1] == '"')
                {
                    champ.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    entreGuillemets = false;
                }
                else
                {
                    champ.Append(c);
                }
            }
            else if (c == '"' && champ.Length == 0)
            {
                entreGuillemets = true;
            }
            else if (c == separateur)
            {
                ligne.Add(champ.ToString());
                champ.Clear();
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < texte.Length && texte[i + 1] == '\n')
                {
                    i++;
                }

                ligne.Add(champ.ToString());
                champ.Clear();
                if (ligne.Any(v => v.Length > 0))
                {
                    lignes.Add(ligne);
                }

                ligne = [];
            }
            else
            {
                champ.Append(c);
            }
        }

        ligne.Add(champ.ToString());
        if (ligne.Any(v => v.Length > 0))
        {
            lignes.Add(ligne);
        }

        if (lignes.Count == 0)
        {
            throw new FormatException("Le fichier CSV ne contient aucune ligne.");
        }

        return new Tableau(lignes[0].Select(c => c.Trim()).ToList(), lignes.Skip(1).ToList());
    }

    private static char Detecter(string texte)
    {
        var premiere = texte.Split('\n', 2)[0];
        return new[] { ';', '\t', ',' }.OrderByDescending(s => premiere.Count(c => c == s)).First();
    }
}
