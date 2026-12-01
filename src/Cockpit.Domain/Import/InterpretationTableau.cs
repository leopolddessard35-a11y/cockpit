using System.Globalization;

namespace Cockpit.Domain.Import;

public enum GenreTableau
{
    LignesBudgetaires,
    Jalons,
    NonReconnu,
}

/// <summary>Ligne budgétaire lue (en jours, décision n° 5) ; une valeur absente reste <c>null</c>.</summary>
public sealed record LigneBudgetaireLue(string Libelle, decimal? Prevu, decimal? Consomme, decimal? ResteAFaire);

public sealed record JalonLu(string Libelle, DateOnly Date);

public sealed record TableauInterprete(
    GenreTableau Genre,
    IReadOnlyList<LigneBudgetaireLue> LignesBudgetaires,
    IReadOnlyList<JalonLu> Jalons,
    IReadOnlyList<string> Avertissements,
    string Resume);

/// <summary>
/// Reconnaît le contenu d'un budget ou d'un planning importé d'après ses en-têtes de colonnes (CDC §3).
/// Ce qui n'est pas lisible est signalé, jamais deviné.
/// </summary>
public static class InterpretationTableau
{
    private static readonly string[] Libelles = ["ligne budgetaire", "ligne", "libelle", "poste", "lot", "designation", "intitule", "jalon", "etape"];
    private static readonly string[] Prevus = ["prevu", "budget", "budget initial", "charge prevue"];
    private static readonly string[] Consommes = ["consomme", "conso", "realise", "depense"];
    private static readonly string[] Restes = ["reste a faire", "raf", "reste"];
    private static readonly string[] Dates = ["date", "echeance", "date prevue", "jour"];

    public static TableauInterprete Interpreter(Tableau tableau, DateOnly reference)
    {
        ArgumentNullException.ThrowIfNull(tableau);
        var colonnes = tableau.Colonnes.Select(NormaliserEnTete).ToList();
        int Trouver(string[] noms) => colonnes.FindIndex(c => noms.Any(n => c == n || c.StartsWith(n + " ", StringComparison.Ordinal)));

        var libelle = Trouver(Libelles);
        var prevu = Trouver(Prevus);
        var consomme = Trouver(Consommes);
        var reste = Trouver(Restes);
        var date = Trouver(Dates);
        var liste = string.Join(", ", tableau.Colonnes);

        if (libelle >= 0 && (prevu >= 0 || consomme >= 0 || reste >= 0))
        {
            var lignes = new List<LigneBudgetaireLue>();
            var avertissements = new List<string>();
            for (var i = 0; i < tableau.Lignes.Count; i++)
            {
                var ligne = tableau.Lignes[i];
                var nom = Cellule(ligne, libelle).Trim();
                if (nom.Length == 0)
                {
                    continue;
                }

                var illisible = new[] { prevu, consomme, reste }.Where(c => c >= 0)
                    .Select(c => Cellule(ligne, c)).FirstOrDefault(v => v.Trim().Length > 0 && LireNombre(v) is null);
                if (illisible is not null)
                {
                    avertissements.Add($"Ligne {i + 1} ignorée : « {illisible.Trim()} » n'est pas un nombre.");
                    continue;
                }

                lignes.Add(new LigneBudgetaireLue(nom, Nombre(ligne, prevu), Nombre(ligne, consomme), Nombre(ligne, reste)));
            }

            var resume = $"{lignes.Count} {(lignes.Count > 1 ? "lignes budgétaires repérées" : "ligne budgétaire repérée")} (colonnes : {liste}).";
            return new TableauInterprete(GenreTableau.LignesBudgetaires, lignes, [], avertissements, resume);
        }

        if (libelle >= 0 && date >= 0)
        {
            var jalons = new List<JalonLu>();
            var avertissements = new List<string>();
            for (var i = 0; i < tableau.Lignes.Count; i++)
            {
                var ligne = tableau.Lignes[i];
                var nom = Cellule(ligne, libelle).Trim();
                if (nom.Length == 0)
                {
                    continue;
                }

                if (LireDate(Cellule(ligne, date), reference) is { } d)
                {
                    jalons.Add(new JalonLu(nom, d));
                }
                else
                {
                    avertissements.Add($"Ligne {i + 1} ignorée : « {Cellule(ligne, date).Trim()} » n'est pas une date.");
                }
            }

            var resume = $"{jalons.Count} {(jalons.Count > 1 ? "jalons repérés" : "jalon repéré")} (colonnes : {liste}).";
            return new TableauInterprete(GenreTableau.Jalons, [], jalons, avertissements, resume);
        }

        return new TableauInterprete(GenreTableau.NonReconnu, [], [], [],
            $"Colonnes non reconnues ({liste}) : choisir à quoi correspond ce fichier.");
    }

    private static string NormaliserEnTete(string entete)
    {
        var n = Texte.Normaliser(entete);
        var parenthese = n.IndexOf('(', StringComparison.Ordinal);
        return (parenthese >= 0 ? n[..parenthese] : n).Trim();
    }

    private static string Cellule(IReadOnlyList<string> ligne, int index) =>
        index >= 0 && index < ligne.Count ? ligne[index] ?? "" : "";

    private static decimal? Nombre(IReadOnlyList<string> ligne, int index) => index < 0 ? null : LireNombre(Cellule(ligne, index));

    /// <summary>« 37,5 », « 37.5 », « 1 250 », « 12 j » ; <c>null</c> si vide ou illisible.</summary>
    public static decimal? LireNombre(string valeur)
    {
        var v = new string(valeur.Where(c => !char.IsWhiteSpace(c)).ToArray()).TrimEnd('j', 'J', '€').Replace(',', '.');
        return v.Length > 0 && decimal.TryParse(v, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)
            ? n
            : null;
    }

    private static DateOnly? LireDate(string valeur, DateOnly reference)
    {
        var v = valeur.Trim();
        if (DateOnly.TryParseExact(v, ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
        {
            return d;
        }

        if (DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            return DateOnly.FromDateTime(dt);
        }

        return ExtracteurIndices.Analyser(v, reference).Dates.FirstOrDefault()?.Date;
    }
}
