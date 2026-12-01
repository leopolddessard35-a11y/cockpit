using Cockpit.Domain.Calendrier;

namespace Cockpit.Domain.Tests.Calendrier;

/// <summary>
/// Jours ouvrés : week-ends, fériés et congés (CDC §16, décision A15 et A24).
/// Les dates de référence reprennent le jeu de démonstration des maquettes (aujourd'hui = mardi 01/12/2026).
/// </summary>
public class CalendrierTravailTests
{
    private static DateOnly J(string iso) => DateOnly.Parse(iso);
    private static readonly CalendrierTravail Calendrier = new();

    [Theory]
    [InlineData("2026-12-01", true)]  // mardi
    [InlineData("2026-12-05", false)] // samedi
    [InlineData("2026-12-06", false)] // dimanche
    [InlineData("2026-12-24", true)]  // veille de Noël, ouvré
    [InlineData("2026-12-25", false)] // Noël
    [InlineData("2026-05-14", false)] // Ascension
    [InlineData("2027-01-01", false)] // jour de l'an
    public void Reconnait_un_jour_ouvre(string jour, bool attendu)
    {
        Assert.Equal(attendu, Calendrier.EstOuvre(J(jour)));
    }

    [Theory]
    [InlineData("2026-11-23", "2026-12-01", 6)] // relance r1 des maquettes : « sans réponse depuis 6 jours ouvrés »
    [InlineData("2026-11-24", "2026-12-01", 5)]
    [InlineData("2026-11-27", "2026-12-01", 2)]
    [InlineData("2026-12-01", "2026-12-01", 0)]
    [InlineData("2026-12-24", "2026-12-28", 1)] // Noël et week-end exclus
    [InlineData("2026-12-31", "2027-01-04", 1)] // jour de l'an et week-end exclus
    public void Compte_les_jours_ouvres_ecoules(string debut, string fin, int attendu)
    {
        Assert.Equal(attendu, Calendrier.JoursOuvresEntre(J(debut), J(fin)));
    }

    [Fact]
    public void Rend_un_decompte_negatif_si_la_fin_precede_le_debut()
    {
        Assert.Equal(-6, Calendrier.JoursOuvresEntre(J("2026-12-01"), J("2026-11-23")));
    }

    [Theory]
    [InlineData("2026-12-01", 3, "2026-12-04")]  // délai client de 3 jours ouvrés (maquettes)
    [InlineData("2026-12-24", 1, "2026-12-28")]
    [InlineData("2026-12-31", 1, "2027-01-04")]
    [InlineData("2026-05-13", 1, "2026-05-15")]  // pont de l'Ascension
    [InlineData("2026-12-05", 1, "2026-12-07")]  // départ un samedi
    [InlineData("2026-12-28", -1, "2026-12-24")] // vers le passé
    [InlineData("2026-12-05", 0, "2026-12-05")]  // zéro : date inchangée
    public void Ajoute_des_jours_ouvres(string depart, int nombre, string attendu)
    {
        Assert.Equal(J(attendu), Calendrier.AjouterJoursOuvres(J(depart), nombre));
    }

    [Theory]
    [InlineData("2026-12-25", "2026-12-28")]
    [InlineData("2026-12-01", "2026-12-01")]
    public void Reporte_au_premier_jour_ouvre(string jour, string attendu)
    {
        Assert.Equal(J(attendu), Calendrier.PremierJourOuvre(J(jour)));
    }

    [Theory]
    [InlineData("2026-12-26", "2026-12-24")] // samedi après Noël
    [InlineData("2026-12-25", "2026-12-24")]
    [InlineData("2026-12-24", "2026-12-24")]
    public void Ramene_une_echeance_au_dernier_jour_ouvre_precedent(string echeance, string attendu)
    {
        Assert.Equal(J(attendu), Calendrier.RamenerAuJourOuvrePrecedent(J(echeance)));
    }

    [Theory]
    [InlineData("2026-12-05", "Samedi")]
    [InlineData("2026-12-06", "Dimanche")]
    [InlineData("2026-12-25", "Jour férié : Noël")]
    public void Explique_pourquoi_un_jour_n_est_pas_ouvre(string jour, string motif)
    {
        Assert.Equal(motif, Calendrier.MotifNonOuvre(J(jour)));
    }

    [Fact]
    public void Ne_donne_aucun_motif_pour_un_jour_ouvre()
    {
        Assert.Null(Calendrier.MotifNonOuvre(J("2026-12-01")));
    }

    [Fact]
    public void Exclut_les_conges_du_decompte_utilisateur()
    {
        var conges = new Absence(J("2026-12-07"), J("2026-12-11"), TypeAbsence.Conge);
        var calendrier = new CalendrierTravail(absences: [conges]);

        Assert.False(calendrier.EstOuvre(J("2026-12-08")));
        Assert.Equal("Congé", calendrier.MotifNonOuvre(J("2026-12-08")));
        Assert.Equal(J("2026-12-14"), calendrier.AjouterJoursOuvres(J("2026-12-04"), 1));
    }

    [Fact]
    public void Laisse_vieillir_les_attentes_client_pendant_un_conge()
    {
        // A24 : l'ancienneté d'une attente client se compte sans tenir compte des congés de l'utilisateur.
        var conges = new Absence(J("2026-11-30"), J("2026-12-04"), TypeAbsence.Conge);
        var calendrier = new CalendrierTravail(absences: [conges]);

        Assert.Equal(5, calendrier.JoursOuvresEntre(J("2026-11-27"), J("2026-12-04"), Decompte.Ouvre));
        Assert.Equal(0, calendrier.JoursOuvresEntre(J("2026-11-27"), J("2026-12-04"), Decompte.Utilisateur));
        Assert.True(calendrier.EstOuvre(J("2026-12-01"), Decompte.Ouvre));
    }

    [Fact]
    public void Garde_ouvre_un_jour_de_demi_conge()
    {
        // A15 : une demi-journée compte 0,5 en capacité, mais le jour reste ouvré pour les délais.
        var apresMidi = new Absence(J("2026-12-07"), J("2026-12-07"), TypeAbsence.Rtt, DebutApresMidi: true);
        var calendrier = new CalendrierTravail(absences: [apresMidi]);

        Assert.True(calendrier.EstOuvre(J("2026-12-07")));
        Assert.Equal(0.5m, calendrier.FractionTravaillee(J("2026-12-07")));
        Assert.Equal(1m, calendrier.FractionTravaillee(J("2026-12-08")));
        Assert.Equal(0m, calendrier.FractionTravaillee(J("2026-12-05")));
    }

    [Fact]
    public void Calcule_la_capacite_d_un_sprint()
    {
        // Sprint du 14 au 25/12/2026 : 9 jours ouvrés (Noël exclu).
        // Congé le 24/12 et RTT l'après-midi du 23/12 : 7,5 jours disponibles.
        var calendrier = new CalendrierTravail(absences:
        [
            new Absence(J("2026-12-23"), J("2026-12-23"), TypeAbsence.Rtt, DebutApresMidi: true),
            new Absence(J("2026-12-24"), J("2026-12-24"), TypeAbsence.Conge),
        ]);

        var capacite = calendrier.Capacite(J("2026-12-14"), J("2026-12-25"));

        Assert.Equal(7.5m, capacite.Disponible);
        Assert.Equal(9, capacite.JoursOuvres);
        Assert.Equal("7,5 jours ouvrés sur 9", capacite.Libelle);
    }

    [Fact]
    public void Gere_un_conge_sur_plusieurs_jours_avec_demi_journees_aux_bornes()
    {
        // Du mercredi 09/12 après-midi au lundi 14/12 midi.
        var conges = new Absence(J("2026-12-09"), J("2026-12-14"), TypeAbsence.Conge, DebutApresMidi: true, FinMidi: true);
        var calendrier = new CalendrierTravail(absences: [conges]);

        Assert.Equal(0.5m, calendrier.FractionTravaillee(J("2026-12-09")));
        Assert.Equal(0m, calendrier.FractionTravaillee(J("2026-12-10")));
        Assert.Equal(0m, calendrier.FractionTravaillee(J("2026-12-11")));
        Assert.Equal(0.5m, calendrier.FractionTravaillee(J("2026-12-14")));
        Assert.Equal(2m, calendrier.Capacite(J("2026-12-09"), J("2026-12-15")).Disponible);
    }

    [Fact]
    public void Applique_les_options_du_calendrier()
    {
        var calendrier = new CalendrierTravail(OptionsCalendrier.ParDefaut with { LundiPentecoteTravaille = true });

        Assert.True(calendrier.EstOuvre(J("2026-05-25")));
    }

    [Fact]
    public void Refuse_un_conge_qui_finit_avant_de_commencer()
    {
        var erreur = Assert.Throws<ArgumentException>(() =>
            new Absence(J("2026-12-11"), J("2026-12-07"), TypeAbsence.Conge));

        Assert.Contains("Corriger la date de fin", erreur.Message);
    }

    [Fact]
    public void Refuse_une_journee_unique_marquee_a_la_fois_matin_et_apres_midi()
    {
        Assert.Throws<ArgumentException>(() =>
            new Absence(J("2026-12-07"), J("2026-12-07"), TypeAbsence.Conge, DebutApresMidi: true, FinMidi: true));
    }

    [Fact]
    public void Termine_meme_si_les_conges_couvrent_une_tres_longue_periode()
    {
        var sabbatique = new Absence(J("2026-01-01"), J("2045-12-31"), TypeAbsence.AutreAbsence);
        var calendrier = new CalendrierTravail(absences: [sabbatique]);

        var erreur = Assert.Throws<InvalidOperationException>(() => calendrier.AjouterJoursOuvres(J("2026-12-01"), 1));
        Assert.Contains("Vérifier les congés saisis", erreur.Message);
    }
}
