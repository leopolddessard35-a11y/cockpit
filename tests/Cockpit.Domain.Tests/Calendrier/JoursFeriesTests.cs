using Cockpit.Domain.Calendrier;

namespace Cockpit.Domain.Tests.Calendrier;

/// <summary>Jours fériés français calculés hors ligne (CDC §16).</summary>
public class JoursFeriesTests
{
    private static DateOnly J(string iso) => DateOnly.Parse(iso);

    [Theory]
    [InlineData(2024, "2024-03-31")]
    [InlineData(2025, "2025-04-20")]
    [InlineData(2026, "2026-04-05")]
    [InlineData(2027, "2027-03-28")]
    [InlineData(2028, "2028-04-16")]
    [InlineData(2029, "2029-04-01")]
    [InlineData(2030, "2030-04-21")]
    public void Calcule_le_dimanche_de_Paques(int annee, string attendu)
    {
        Assert.Equal(J(attendu), JoursFeries.DimancheDePaques(annee));
    }

    [Fact]
    public void Liste_les_11_jours_feries_de_2026()
    {
        var feries = JoursFeries.Lister(2026, OptionsCalendrier.ParDefaut);

        var attendus = new[]
        {
            ("2026-01-01", "Jour de l'an"),
            ("2026-04-06", "Lundi de Pâques"),
            ("2026-05-01", "Fête du Travail"),
            ("2026-05-08", "Victoire 1945"),
            ("2026-05-14", "Ascension"),
            ("2026-05-25", "Lundi de Pentecôte"),
            ("2026-07-14", "Fête nationale"),
            ("2026-08-15", "Assomption"),
            ("2026-11-01", "Toussaint"),
            ("2026-11-11", "Armistice 1918"),
            ("2026-12-25", "Noël"),
        };
        Assert.Equal(
            attendus.Select(a => new JourFerie(J(a.Item1), a.Item2)),
            feries);
    }

    [Theory]
    [InlineData(2027, "2027-03-29", "2027-05-06", "2027-05-17")]
    [InlineData(2028, "2028-04-17", "2028-05-25", "2028-06-05")]
    [InlineData(2030, "2030-04-22", "2030-05-30", "2030-06-10")]
    public void Place_les_feries_mobiles_par_rapport_a_Paques(int annee, string lundiPaques, string ascension, string lundiPentecote)
    {
        var dates = JoursFeries.Lister(annee, OptionsCalendrier.ParDefaut).Select(f => f.Date).ToList();

        Assert.Contains(J(lundiPaques), dates);
        Assert.Contains(J(ascension), dates);
        Assert.Contains(J(lundiPentecote), dates);
    }

    [Theory]
    [InlineData(2024)]
    [InlineData(2026)]
    [InlineData(2031)]
    [InlineData(2035)]
    public void Compte_toujours_11_jours_distincts_par_defaut(int annee)
    {
        var dates = JoursFeries.Lister(annee, OptionsCalendrier.ParDefaut).Select(f => f.Date).ToList();

        Assert.Equal(11, dates.Count);
        Assert.Equal(11, dates.Distinct().Count());
        Assert.All(dates, d => Assert.Equal(annee, d.Year));
    }

    [Fact]
    public void Retire_le_lundi_de_Pentecote_si_journee_de_solidarite_travaillee()
    {
        var options = OptionsCalendrier.ParDefaut with { LundiPentecoteTravaille = true };

        var dates = JoursFeries.Lister(2026, options).Select(f => f.Date).ToList();

        Assert.Equal(10, dates.Count);
        Assert.DoesNotContain(J("2026-05-25"), dates);
    }

    [Fact]
    public void Ajoute_vendredi_saint_et_Saint_Etienne_en_Alsace_Moselle()
    {
        var options = OptionsCalendrier.ParDefaut with { FeriesAlsaceMoselle = true };

        var feries = JoursFeries.Lister(2026, options);

        Assert.Equal(13, feries.Count);
        Assert.Contains(new JourFerie(J("2026-04-03"), "Vendredi saint"), feries);
        Assert.Contains(new JourFerie(J("2026-12-26"), "Saint-Étienne"), feries);
    }

    [Fact]
    public void Desactive_les_feries_d_Alsace_Moselle_par_defaut()
    {
        Assert.False(OptionsCalendrier.ParDefaut.FeriesAlsaceMoselle);
        Assert.False(OptionsCalendrier.ParDefaut.LundiPentecoteTravaille);
    }
}
