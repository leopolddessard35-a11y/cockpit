using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Cockpit.Domain.Import;

/// <summary>Objet de mail nettoyé des préfixes de réponse et de transfert (« RE: », « TR: »…), CDC §7.</summary>
public static partial class Objet
{
    // RE, RÉ, TR, FW, FWD, AW, WG, avec ou sans espace avant les deux-points, numérotation éventuelle « RE[2]: ».
    [GeneratedRegex(@"^\s*(re|ré|tr|fw|fwd|aw|wg)\s*(\[\d+\])?\s*:\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Prefixe();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Espaces();

    public static string Nettoyer(string? objet)
    {
        var texte = objet ?? "";
        string precedent;
        do
        {
            precedent = texte;
            texte = Prefixe().Replace(texte, "", 1);
        }
        while (texte != precedent);

        return Espaces().Replace(texte, " ").Trim();
    }

    /// <summary>Clé de comparaison : objet nettoyé, sans accents ni casse.</summary>
    public static string Cle(string? objet) => Texte.Normaliser(Nettoyer(objet));
}

/// <summary>Normalisation de texte pour les comparaisons (accents, casse, espaces).</summary>
public static partial class Texte
{
    [GeneratedRegex(@"\s+")]
    private static partial Regex Espaces();

    public static string SansAccents(string texte)
    {
        var decompose = texte.Normalize(NormalizationForm.FormD);
        var sortie = new StringBuilder(decompose.Length);
        foreach (var c in decompose)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sortie.Append(c);
            }
        }

        return sortie.ToString().Normalize(NormalizationForm.FormC);
    }

    public static string Normaliser(string texte) =>
        Espaces().Replace(SansAccents(texte).ToLowerInvariant(), " ").Trim();
}
