using System.Text.RegularExpressions;

namespace Cockpit.Domain.Import;

/// <summary>Projet reconnu dans l'objet d'un message, avec l'étiquette qui l'a désigné.</summary>
public sealed record ProjetReconnu(ProjetClassable Projet, string Etiquette);

/// <summary>
/// Reconnaissance d'un projet par l'étiquette entre crochets de l'objet : « [ACF] Point du lundi », « RE: [FHW - MEP] … ».
/// L'étiquette est comparée, sans casse ni accents, au nom du projet, aux noms de son client et de ses modules,
/// puis à ses mots-clés d'import (comparaison du mot entier). Une étiquette qui désigne deux projets, ou aucun,
/// ne décide rien : le message reste à classer par l'utilisateur.
/// </summary>
public static partial class EtiquettesObjet
{
    [GeneratedRegex(@"\[([^\[\]\r\n]{1,80})\]", RegexOptions.CultureInvariant)]
    private static partial Regex Crochets();

    [GeneratedRegex(@"\s*[-–—/:|,;+&]\s*|\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Separateurs();

    /// <summary>Textes entre crochets de l'objet, dans l'ordre, sans doublon.</summary>
    public static IReadOnlyList<string> Extraire(string? objet)
    {
        if (string.IsNullOrWhiteSpace(objet))
        {
            return [];
        }

        return Crochets().Matches(objet).Select(m => m.Groups[1].Value.Trim())
            .Where(e => e.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Le projet désigné sans ambiguïté par l'objet, ou <c>null</c>.</summary>
    public static ProjetReconnu? Reconnaitre(string? objet, IReadOnlyList<ProjetClassable> projets)
    {
        ArgumentNullException.ThrowIfNull(projets);
        var etiquettes = Extraire(objet);
        if (etiquettes.Count == 0 || projets.Count == 0)
        {
            return null;
        }

        ProjetReconnu? trouve = null;
        foreach (var etiquette in etiquettes)
        {
            var candidats = new List<string> { Texte.Normaliser(etiquette) };
            candidats.AddRange(Separateurs().Split(etiquette).Select(Texte.Normaliser));
            var visibles = candidats.Where(c => c.Length > 0).ToHashSet(StringComparer.Ordinal);

            var concernes = projets.Where(p => NomsReconnus(p).Any(visibles.Contains)).ToList();
            if (concernes.Count > 1)
            {
                return null;
            }

            if (concernes.Count == 1)
            {
                if (trouve is not null && trouve.Projet.Id != concernes[0].Id)
                {
                    return null;
                }

                trouve ??= new ProjetReconnu(concernes[0], etiquette);
            }
        }

        return trouve;
    }

    private static IEnumerable<string> NomsReconnus(ProjetClassable projet) =>
        projet.Alias.Prepend(projet.Nom).Concat(projet.MotsCles)
            .Select(Texte.Normaliser).Where(n => n.Length > 0);
}
