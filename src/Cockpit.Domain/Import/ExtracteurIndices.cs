using System.Globalization;
using System.Text.RegularExpressions;

namespace Cockpit.Domain.Import;

public enum Unite
{
    Euro,
    Jour,
}

/// <summary>Date repérée dans un texte ; <see cref="Butoir"/> si elle suit « avant le », « d'ici le »…</summary>
public sealed record DateReperee(DateOnly Date, string Extrait, bool Butoir);

public sealed record MontantRepere(decimal Valeur, Unite Unite, string Extrait);

/// <summary>Demande explicite (« merci de confirmer avant le 12 »), avec sa date butoir si elle en a une.</summary>
public sealed record DemandeReperee(string Phrase, DateOnly? Butoir);

public sealed record IndicesExtraits(
    IReadOnlyList<DateReperee> Dates,
    IReadOnlyList<MontantRepere> Montants,
    IReadOnlyList<DemandeReperee> Demandes,
    string Langue);

/// <summary>
/// Analyse locale d'un texte (CDC §3) : dates, montants, demandes explicites et langue.
/// Tout est proposé à l'utilisateur, rien n'est appliqué sans validation.
/// </summary>
public static partial class ExtracteurIndices
{
    private const string Mois =
        "janvier|janv\\.?|février|fevrier|févr\\.?|fevr\\.?|mars|avril|avr\\.?|mai|juin|juillet|juil\\.?|août|aout|" +
        "septembre|sept\\.?|octobre|oct\\.?|novembre|nov\\.?|décembre|decembre|déc\\.?|dec\\.?";

    [GeneratedRegex(@"(?<![\d/])(\d{1,2})/(\d{1,2})(?:/(\d{4}|\d{2}))?(?![\d/])")]
    private static partial Regex DateNumerique();

    [GeneratedRegex(@"\b(?:(?:lundi|mardi|mercredi|jeudi|vendredi|samedi|dimanche)\s+)?(\d{1,2})(?:er)?\s+(" + Mois + @")(?:\s+(\d{4}))?", RegexOptions.IgnoreCase)]
    private static partial Regex DateEnLettres();

    [GeneratedRegex(@"\b(?:avant le|d'ici le|d’ici le|au plus tard le|jusqu'au|jusqu’au|pour le)\s+(\d{1,2})(?:er)?\b", RegexOptions.IgnoreCase)]
    private static partial Regex JourSeul();

    [GeneratedRegex(@"(?:avant le|d'ici le|d’ici le|d'ici au|au plus tard(?: le)?|jusqu'au|jusqu’au|pour le|date limite|butoir|délai)\s*(?:\S+\s+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex IndicateurButoir();

    [GeneratedRegex(@"(?<![\d,])(\d{1,3}(?:[   ]\d{3})+|\d+)(?:,(\d{1,2}))?\s*(k\s?€|€|eur\b|euros?\b|jours?-homme|jours?(?!\s*ouvr)|jh\b|j\b)", RegexOptions.IgnoreCase)]
    private static partial Regex Montant();

    [GeneratedRegex(@"(?<=[.!?…])\s+|\r?\n+")]
    private static partial Regex FinDePhrase();

    [GeneratedRegex(@"\b(merci de (?!votre|pour)|pouvez-vous|pourriez-vous|pourrais-tu|peux-tu|veuillez (?!trouver)|je vous remercie de|serait-il possible|à confirmer|a confirmer)", RegexOptions.IgnoreCase)]
    private static partial Regex FormuleDeDemande();

    [GeneratedRegex(@"[\p{L}']+")]
    private static partial Regex Mots();

    private static readonly HashSet<string> MotsFrancais =
        ["le", "la", "les", "de", "des", "du", "et", "est", "pour", "avec", "une", "un", "vous", "nous", "sur", "dans", "que", "qui", "merci", "bonjour", "voici", "au", "aux"];

    private static readonly HashSet<string> MotsAnglais =
        ["the", "and", "of", "to", "is", "for", "with", "please", "you", "we", "on", "in", "that", "hello", "thanks", "attached", "find", "next"];

    public static IndicesExtraits Analyser(string? texte, DateOnly reference)
    {
        var t = texte ?? "";
        return new IndicesExtraits(ExtraireDates(t, reference), ExtraireMontants(t), ExtraireDemandes(t, reference), DetecterLangue(t));
    }

    private static List<DateReperee> ExtraireDates(string texte, DateOnly reference)
    {
        var trouvees = new List<(int Debut, int Fin, DateReperee Date)>();

        foreach (Match m in DateNumerique().Matches(texte))
        {
            var jour = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var mois = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            int? annee = m.Groups[3].Success ? AnneeComplete(m.Groups[3].Value) : null;
            Ajouter(trouvees, texte, m, Resoudre(jour, mois, annee, reference));
        }

        foreach (Match m in DateEnLettres().Matches(texte))
        {
            var jour = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var mois = NumeroMois(m.Groups[2].Value);
            int? annee = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : null;
            Ajouter(trouvees, texte, m, Resoudre(jour, mois, annee, reference));
        }

        foreach (Match m in JourSeul().Matches(texte))
        {
            var groupe = m.Groups[1];
            if (trouvees.Any(t => groupe.Index < t.Fin && groupe.Index + groupe.Length > t.Debut))
            {
                continue;
            }

            var jour = int.Parse(groupe.Value, CultureInfo.InvariantCulture);
            var date = ProchainJourDuMois(jour, reference);
            if (date is { } d)
            {
                trouvees.Add((m.Index, m.Index + m.Length, new DateReperee(d, m.Value, Butoir: true)));
            }
        }

        return trouvees.OrderBy(t => t.Debut).Select(t => t.Date).ToList();
    }

    private static void Ajouter(List<(int, int, DateReperee)> trouvees, string texte, Match m, DateOnly? date)
    {
        if (date is not { } d)
        {
            return;
        }

        var avant = texte[Math.Max(0, m.Index - 30)..m.Index];
        trouvees.Add((m.Index, m.Index + m.Length, new DateReperee(d, m.Value, IndicateurButoir().IsMatch(avant))));
    }

    private static int AnneeComplete(string annee) =>
        annee.Length == 2 ? 2000 + int.Parse(annee, CultureInfo.InvariantCulture) : int.Parse(annee, CultureInfo.InvariantCulture);

    /// <summary>Sans année, retient l'année qui place la date à moins de six mois de la date de référence.</summary>
    private static DateOnly? Resoudre(int jour, int mois, int? annee, DateOnly reference)
    {
        if (mois is < 1 or > 12 || jour < 1)
        {
            return null;
        }

        var an = annee ?? reference.Year;
        if (jour > DateTime.DaysInMonth(an, mois))
        {
            return null;
        }

        var date = new DateOnly(an, mois, jour);
        if (annee is null)
        {
            if (date < reference.AddMonths(-6))
            {
                date = date.AddYears(1);
            }
            else if (date > reference.AddMonths(6))
            {
                date = date.AddYears(-1);
            }
        }

        return date;
    }

    private static DateOnly? ProchainJourDuMois(int jour, DateOnly reference)
    {
        for (var decalage = 0; decalage < 3; decalage++)
        {
            var mois = reference.AddMonths(decalage);
            if (jour >= 1 && jour <= DateTime.DaysInMonth(mois.Year, mois.Month))
            {
                var date = new DateOnly(mois.Year, mois.Month, jour);
                if (date >= reference)
                {
                    return date;
                }
            }
        }

        return null;
    }

    private static int NumeroMois(string nom)
    {
        var n = Texte.SansAccents(nom).ToLowerInvariant().TrimEnd('.');
        return n switch
        {
            _ when n.StartsWith("janv", StringComparison.Ordinal) => 1,
            _ when n.StartsWith("fev", StringComparison.Ordinal) => 2,
            "mars" => 3,
            _ when n.StartsWith("avr", StringComparison.Ordinal) => 4,
            "mai" => 5,
            "juin" => 6,
            _ when n.StartsWith("juil", StringComparison.Ordinal) => 7,
            "aout" => 8,
            _ when n.StartsWith("sept", StringComparison.Ordinal) => 9,
            _ when n.StartsWith("oct", StringComparison.Ordinal) => 10,
            _ when n.StartsWith("nov", StringComparison.Ordinal) => 11,
            _ => 12,
        };
    }

    private static List<MontantRepere> ExtraireMontants(string texte)
    {
        var montants = new List<MontantRepere>();
        foreach (Match m in Montant().Matches(texte))
        {
            var entier = new string(m.Groups[1].Value.Where(char.IsDigit).ToArray());
            var valeur = decimal.Parse(entier, CultureInfo.InvariantCulture);
            if (m.Groups[2].Success)
            {
                valeur += decimal.Parse("0." + m.Groups[2].Value, CultureInfo.InvariantCulture);
            }

            var unite = m.Groups[3].Value.ToLowerInvariant().Replace(" ", "", StringComparison.Ordinal);
            if (unite == "k€")
            {
                valeur *= 1000m;
            }

            montants.Add(new MontantRepere(valeur, unite.StartsWith('j') ? Unite.Jour : Unite.Euro, m.Value.Trim()));
        }

        return montants;
    }

    private static List<DemandeReperee> ExtraireDemandes(string texte, DateOnly reference)
    {
        var demandes = new List<DemandeReperee>();
        foreach (var brute in FinDePhrase().Split(texte))
        {
            var phrase = brute.Trim();
            if (phrase.Length == 0 || !(FormuleDeDemande().IsMatch(phrase) || phrase.EndsWith('?')))
            {
                continue;
            }

            var dates = ExtraireDates(phrase, reference);
            var butoir = dates.FirstOrDefault(d => d.Butoir) ?? dates.FirstOrDefault();
            demandes.Add(new DemandeReperee(phrase, butoir?.Date));
        }

        return demandes;
    }

    private static string DetecterLangue(string texte)
    {
        var mots = Mots().Matches(texte.ToLowerInvariant()).Select(m => m.Value).ToList();
        var fr = mots.Count(MotsFrancais.Contains);
        var en = mots.Count(MotsAnglais.Contains);
        if (Math.Max(fr, en) < 3)
        {
            return "inconnue";
        }

        return fr >= en ? "fr" : "en";
    }
}
