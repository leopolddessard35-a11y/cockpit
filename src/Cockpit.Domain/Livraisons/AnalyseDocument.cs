using System.Globalization;
using System.Text.RegularExpressions;
using Cockpit.Domain.Import;

namespace Cockpit.Domain.Livraisons;

public enum GenreDocument
{
    Inconnu,
    Devis,
    Pv,
}

/// <summary>Ce qu'on lit dans un devis ou un PV normé. Tout champ non trouvé reste vide : rien n'est deviné.</summary>
public sealed record DocumentContractuel(
    GenreDocument Genre,
    string? Numero,
    string Objet,
    DateOnly? Date,
    decimal? Jours,
    decimal? MontantEuros,
    IReadOnlyList<string> NumerosDevisCites,
    TypePv? TypePv,
    bool Signe,
    DateOnly? DateSignature);

/// <summary>
/// Lecture des devis et des PV (décision A50). Les devis et PV sont « normés » : numéro, date, jours, montant, rappel du devis dans
/// le PV, mention de signature. Les motifs ci-dessous sont **génériques** et à caler sur les vrais modèles de l'utilisateur ;
/// ce qui n'est pas reconnu est laissé vide et se corrige à la validation.
/// </summary>
public static partial class AnalyseDocument
{
    // Un numéro : lettres, chiffres, tirets, barres, avec au moins un chiffre (« D-2026-014 », « DEV/26/0042 », « 2026-014 »).
    private const string Numero = @"([A-Za-z0-9][A-Za-z0-9_\-/\.]{1,30})";

    [GeneratedRegex(@"proc[eè]s[- ]verbal|\bPV\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MotPv();

    [GeneratedRegex(@"\bdevis\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MotDevis();

    [GeneratedRegex(@"(?:devis|r[ée]f(?:[ée]rence)?\.?\s*(?:du\s+)?devis)\s*(?:n[°ºo]\.?|num[ée]ro|r[ée]f\.?|r[ée]f[ée]rence)?\s*[:#]?\s*" + Numero, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumeroDevis();

    [GeneratedRegex(@"(?:proc[eè]s[- ]verbal|\bPV\b)[^\n]{0,60}?n[°ºo]\.?\s*[:#]?\s*" + Numero + @"|\b(PV[-_/]?\d{2,4}[-_/]\d{2,5})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumeroPv();

    [GeneratedRegex(@"\b(\d{1,2})[/.\-](\d{1,2})[/.\-](\d{4})\b|\b(\d{4})-(\d{2})-(\d{2})\b", RegexOptions.CultureInvariant)]
    private static partial Regex DateNumerique();

    [GeneratedRegex(@"(?:sign[ée]e?\s+le|date\s+de\s+signature|bon\s+pour\s+accord)[^\n\d]{0,40}(\d{1,2}[/.\-]\d{1,2}[/.\-]\d{4}|\d{4}-\d{2}-\d{2})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DateSignatureRx();

    [GeneratedRegex(@"total[^\n]{0,60}?(\d+(?:[.,]\d+)?)\s*(?:jours?|jh|j\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JoursTotal();

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*(?:jours?|jh)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JoursAny();

    [GeneratedRegex(@"(\d{1,3}(?:[   .]\d{3})+(?:,\d{1,2})?|\d+(?:,\d{1,2})?)\s*(?:€|eur\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Montant();

    [GeneratedRegex(@"^\s*(?:objet|intitul[ée]|projet)\s*:\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex LigneObjet();

    public static DocumentContractuel Analyser(string texte, string nomFichier)
    {
        ArgumentNullException.ThrowIfNull(texte);
        var debut = texte.Length > 600 ? texte[..600] : texte;
        var nom = Path.GetFileNameWithoutExtension(nomFichier ?? "");
        var genre = Genre(debut, nom, texte);

        var devisCites = NumeroDevis().Matches(texte).Select(m => Nettoyer(m.Groups[1].Value)).Where(EstUnNumero).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var numero = genre switch
        {
            GenreDocument.Pv => NumeroPv().Matches(texte).Select(m => Nettoyer(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)).FirstOrDefault(EstUnNumero),
            GenreDocument.Devis => devisCites.FirstOrDefault(),
            _ => null,
        };
        if (genre == GenreDocument.Devis)
        {
            devisCites = [];   // le devis ne cite pas d'autre devis que lui-même
        }
        else if (genre == GenreDocument.Pv && numero is not null)
        {
            devisCites = devisCites.Where(n => !string.Equals(n, numero, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var signature = DateSignatureRx().Match(texte) is { Success: true } s ? LireDate(s.Groups[1].Value) : null;
        var objet = LigneObjet().Match(texte) is { Success: true } o ? o.Groups[1].Value.Trim() : nom;
        return new DocumentContractuel(
            genre, numero, objet, Premiere(texte, signature), Jours(texte), MontantTotal(texte), devisCites,
            genre == GenreDocument.Pv ? TypeDePv(debut) : null, signature is not null, signature);
    }

    private static GenreDocument Genre(string debut, string nom, string texte)
    {
        if (MotPv().IsMatch(debut) || MotPv().IsMatch(nom))
        {
            return GenreDocument.Pv;
        }

        if (MotDevis().IsMatch(debut) || MotDevis().IsMatch(nom) || (MotDevis().Matches(texte).Count >= 3 && texte.Contains("bon pour accord", StringComparison.OrdinalIgnoreCase)))
        {
            return GenreDocument.Devis;
        }

        return GenreDocument.Inconnu;
    }

    private static TypePv? TypeDePv(string debut)
    {
        if (Regex.IsMatch(debut, @"mise\s+en\s+prod|\bMEP\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            return Livraisons.TypePv.Mep;
        }

        return Regex.IsMatch(debut, @"recette", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? Livraisons.TypePv.Recette : null;
    }

    private static string Nettoyer(string n) => n.Trim().TrimEnd('.', '-', '/', ',', ';', ':');

    /// <summary>Un numéro porte au moins un chiffre et n'est ni une date ni un mot ordinaire.</summary>
    private static bool EstUnNumero(string? n) =>
        !string.IsNullOrWhiteSpace(n) && n.Length >= 3 && n.Any(char.IsDigit) && !DateNumerique().IsMatch(n);

    private static DateOnly? LireDate(string valeur)
    {
        var m = DateNumerique().Match(valeur);
        if (!m.Success)
        {
            return null;
        }

        var (j, mo, a) = m.Groups[1].Success
            ? (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture))
            : (int.Parse(m.Groups[6].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture));
        return mo is >= 1 and <= 12 && a is >= 2000 and <= 2100 && j >= 1 && j <= DateTime.DaysInMonth(a, mo) ? new DateOnly(a, mo, j) : null;
    }

    /// <summary>Date du document : la première date écrite qui n'est pas la date de signature.</summary>
    private static DateOnly? Premiere(string texte, DateOnly? signature)
    {
        foreach (Match m in DateNumerique().Matches(texte))
        {
            if (LireDate(m.Value) is { } d && d != signature)
            {
                return d;
            }
        }

        return signature;
    }

    private static decimal? Jours(string texte)
    {
        if (JoursTotal().Match(texte) is { Success: true } t)
        {
            return Nombre(t.Groups[1].Value);
        }

        var tous = JoursAny().Matches(texte).Select(m => Nombre(m.Groups[1].Value)).Where(n => n > 0).ToList();
        return tous.Count == 0 ? null : tous.Max();
    }

    private static decimal? MontantTotal(string texte)
    {
        var montants = Montant().Matches(texte).Select(m => (m.Index, Valeur: Nombre(Regex.Replace(m.Groups[1].Value, @"[   .]", "")))).Where(x => x.Valeur > 0).ToList();
        if (montants.Count == 0)
        {
            return null;
        }

        // « Total HT : 7 650,00 € » : le montant qui suit le dernier « total » ; sinon le plus grand.
        var dernierTotal = texte.LastIndexOf("total", StringComparison.OrdinalIgnoreCase);
        var apres = dernierTotal < 0 ? [] : montants.Where(x => x.Index > dernierTotal).ToList();
        return apres.Count > 0 ? apres[0].Valeur : montants.Max(x => x.Valeur);
    }

    private static decimal Nombre(string v) =>
        decimal.TryParse(v.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : 0;
}

/// <summary>Une livraison dont le PV n'est pas encore signé, avec le numéro du devis qui y est lié.</summary>
public sealed record LivrableConnu(Guid JalonId, Guid ProjetId, string Projet, string Libelle, string? DevisNumero);

/// <summary>Rattache un PV lu à la bonne livraison : par le devis qu'il cite d'abord, par les mots de son objet ensuite.</summary>
public static partial class RapprochementPv
{
    private static readonly HashSet<string> MotsBanals = new(StringComparer.OrdinalIgnoreCase)
    {
        "livraison", "livraisons", "livrer", "lot", "projet", "recette", "production", "mise", "mep", "avec", "pour", "dans", "des", "les", "une", "pv", "procès", "verbal",
    };

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant)]
    private static partial Regex Mot();

    /// <summary>La livraison visée, ou <c>null</c> si plusieurs se valent ou si rien ne correspond (jamais de choix au hasard).</summary>
    public static LivrableConnu? Trouver(DocumentContractuel pv, string texte, IReadOnlyList<LivrableConnu> livrables)
    {
        ArgumentNullException.ThrowIfNull(pv);
        var parDevis = livrables.Where(l => l.DevisNumero is not null && pv.NumerosDevisCites.Contains(l.DevisNumero, StringComparer.OrdinalIgnoreCase)).ToList();
        if (parDevis.Count == 1)
        {
            return parDevis[0];
        }

        var candidats = parDevis.Count > 1 ? parDevis : livrables;
        var cible = Texte.Normaliser($"{pv.Objet} {texte[..Math.Min(texte.Length, 1500)]}");
        var notes = candidats.Select(l => (Livrable: l, Score: Score(l.Libelle, cible))).Where(x => x.Score >= (parDevis.Count > 1 ? 1 : 2)).OrderByDescending(x => x.Score).ToList();
        return notes.Count == 1 || (notes.Count > 1 && notes[0].Score > notes[1].Score) ? notes[0].Livrable : null;
    }

    private static int Score(string libelle, string cibleNormalisee)
    {
        var mots = Mot().Matches(Texte.Normaliser(libelle)).Select(m => m.Value).Where(m => (m.Length >= 3 || m.Any(char.IsDigit)) && !MotsBanals.Contains(m)).Distinct().ToList();
        return mots.Count(m => cibleNormalisee.Contains(m, StringComparison.Ordinal));
    }
}
