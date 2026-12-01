namespace Cockpit.Domain.Calendrier;

/// <summary>Jour férié daté et nommé.</summary>
public sealed record JourFerie(DateOnly Date, string Libelle);

/// <summary>
/// Calcul hors ligne des jours fériés français (CDC §16) : 11 jours fixes ou dérivés de Pâques,
/// plus les options « Pentecôte travaillée » et « Alsace-Moselle ».
/// </summary>
public static class JoursFeries
{
    /// <summary>
    /// Dimanche de Pâques du calendrier grégorien (algorithme anonyme de Meeus, Jones et Butcher).
    /// </summary>
    public static DateOnly DimancheDePaques(int annee)
    {
        if (annee is < 1583 or > 9999)
        {
            throw new ArgumentOutOfRangeException(nameof(annee), annee,
                "L'année doit être comprise entre 1583 et 9999. Saisir une année du calendrier grégorien.");
        }

        var a = annee % 19;
        var b = annee / 100;
        var c = annee % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = (19 * a + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + 2 * e + 2 * i - h - k) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var mois = (h + l - 7 * m + 114) / 31;
        var jour = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(annee, mois, jour);
    }

    /// <summary>Liste, dans l'ordre chronologique, les jours fériés de l'année.</summary>
    public static IReadOnlyList<JourFerie> Lister(int annee, OptionsCalendrier options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var paques = DimancheDePaques(annee);
        var feries = new List<JourFerie>
        {
            new(new DateOnly(annee, 1, 1), "Jour de l'an"),
            new(paques.AddDays(1), "Lundi de Pâques"),
            new(new DateOnly(annee, 5, 1), "Fête du Travail"),
            new(new DateOnly(annee, 5, 8), "Victoire 1945"),
            new(paques.AddDays(39), "Ascension"),
            new(new DateOnly(annee, 7, 14), "Fête nationale"),
            new(new DateOnly(annee, 8, 15), "Assomption"),
            new(new DateOnly(annee, 11, 1), "Toussaint"),
            new(new DateOnly(annee, 11, 11), "Armistice 1918"),
            new(new DateOnly(annee, 12, 25), "Noël"),
        };

        if (!options.LundiPentecoteTravaille)
        {
            feries.Add(new JourFerie(paques.AddDays(50), "Lundi de Pentecôte"));
        }

        if (options.FeriesAlsaceMoselle)
        {
            feries.Add(new JourFerie(paques.AddDays(-2), "Vendredi saint"));
            feries.Add(new JourFerie(new DateOnly(annee, 12, 26), "Saint-Étienne"));
        }

        feries.Sort((x, y) => x.Date.CompareTo(y.Date));
        return feries;
    }
}
