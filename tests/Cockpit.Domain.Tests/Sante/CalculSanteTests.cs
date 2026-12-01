using Cockpit.Domain.Calendrier;
using Cockpit.Domain.Sante;

namespace Cockpit.Domain.Tests.Sante;

/// <summary>
/// Indicateur de santé (CDC §4) et décisions A6 à A9 du cadrage.
/// Aujourd'hui = mardi 01/12/2026, comme dans les maquettes.
/// </summary>
public class CalculSanteTests
{
    private static DateOnly J(string iso) => DateOnly.Parse(iso);
    private static readonly DateOnly Aujourdhui = J("2026-12-01");
    private static readonly CalculSante Calcul = new(new CalendrierTravail());

    private static SituationProjet Serein() => new()
    {
        Budget = new BudgetProjet(PrevuInitial: 70, AvenantsSignes: 0, Consomme: 33),
        Echeances = [new EcheanceProjet("Atelier de cadrage v2", J("2026-12-18"), TypeEcheance.Jalon, TachesOuvertes: 1)],
    };

    [Fact]
    public void Est_vert_sans_aucune_condition_d_alerte()
    {
        var sante = Calcul.Evaluer(Serein(), Aujourdhui);

        Assert.Equal(NiveauSante.Vert, sante.Niveau);
        Assert.Empty(sante.Causes);
        Assert.Equal("Aucune condition d'alerte.", sante.Raison);
        Assert.Equal("Vert : aucune condition d'alerte.", sante.InfoBulle);
    }

    // ---------- Budget ----------

    [Fact]
    public void Est_rouge_quand_le_budget_depasse_100_pourcent()
    {
        var situation = Serein() with { Budget = new BudgetProjet(120, 0, 125) };

        var sante = Calcul.Evaluer(situation, Aujourdhui);

        Assert.Equal(NiveauSante.Rouge, sante.Niveau);
        Assert.Equal("Budget consommé à 104 % du prévu (125 j sur 120 j).", sante.Raison);
        Assert.Equal("Rouge : budget consommé à 104 % du prévu (125 j sur 120 j).", sante.InfoBulle);
    }

    [Fact]
    public void Reste_orange_a_exactement_100_pourcent()
    {
        var situation = Serein() with { Budget = new BudgetProjet(100, 0, 100) };

        Assert.Equal(NiveauSante.Orange, Calcul.Evaluer(situation, Aujourdhui).Niveau);
    }

    [Fact]
    public void Est_orange_quand_le_budget_depasse_85_pourcent()
    {
        var situation = Serein() with { Budget = new BudgetProjet(100, 0, 88) };

        var sante = Calcul.Evaluer(situation, Aujourdhui);

        Assert.Equal(NiveauSante.Orange, sante.Niveau);
        Assert.Equal("Budget consommé à 88 % du prévu (88 j sur 100 j).", sante.Raison);
    }

    [Fact]
    public void Reste_vert_a_exactement_85_pourcent()
    {
        var situation = Serein() with { Budget = new BudgetProjet(100, 0, 85) };

        Assert.Equal(NiveauSante.Vert, Calcul.Evaluer(situation, Aujourdhui).Niveau);
    }

    [Fact]
    public void Compte_les_avenants_signes_dans_le_prevu()
    {
        // A8 : prévu = budget initial + avenants signés. 125 j sur 120 + 20 = 89 %.
        var situation = Serein() with { Budget = new BudgetProjet(120, 20, 125) };

        var sante = Calcul.Evaluer(situation, Aujourdhui);

        Assert.Equal(NiveauSante.Orange, sante.Niveau);
        Assert.Equal("Budget consommé à 89 % du prévu (125 j sur 140 j).", sante.Raison);
    }

    [Fact]
    public void Applique_les_seuils_propres_au_projet()
    {
        var situation = Serein() with
        {
            Budget = new BudgetProjet(100, 0, 80),
            Seuils = SeuilsSante.ParDefaut with { BudgetAlerte = 0.75m },
        };

        Assert.Equal(NiveauSante.Orange, Calcul.Evaluer(situation, Aujourdhui).Niveau);
    }

    [Fact]
    public void Ignore_le_budget_tant_qu_aucun_prevu_n_est_saisi()
    {
        var situation = Serein() with { Budget = new BudgetProjet(0, 0, 12) };

        Assert.Equal(NiveauSante.Vert, Calcul.Evaluer(situation, Aujourdhui).Niveau);
    }

    // ---------- Échéances (A6) ----------

    [Fact]
    public void Est_rouge_quand_un_jalon_ou_une_livraison_est_depasse()
    {
        var situation = Serein() with
        {
            Echeances = [new EcheanceProjet("Livraison v2.3", J("2026-11-30"), TypeEcheance.Livraison, TachesOuvertes: 0)],
        };

        var sante = Calcul.Evaluer(situation, Aujourdhui);

        Assert.Equal(NiveauSante.Rouge, sante.Niveau);
        Assert.Equal("Échéance dépassée : livraison « Livraison v2.3 » prévue le 30/11.", sante.Raison);
    }

    [Fact]
    public void Ignore_une_echeance_passee_deja_atteinte()
    {
        var situation = Serein() with
        {
            Echeances = [new EcheanceProjet("Comité", J("2026-11-30"), TypeEcheance.Jalon, TachesOuvertes: 0, Atteinte: true)],
        };

        Assert.Equal(NiveauSante.Vert, Calcul.Evaluer(situation, Aujourdhui).Niveau);
    }

    [Fact]
    public void Est_orange_quand_une_echeance_tombe_sous_5_jours_ouvres_avec_des_taches_ouvertes()
    {
        // Maquettes : « Échéance du 07/12 sous 5 jours ouvrés, avec 3 tâches ouvertes. » (4 jours ouvrés après le 01/12)
        var situation = Serein() with
        {
            Echeances = [new EcheanceProjet("Spécification lot 3", J("2026-12-07"), TypeEcheance.Jalon, TachesOuvertes: 3)],
        };

        var sante = Calcul.Evaluer(situation, Aujourdhui);

        Assert.Equal(NiveauSante.Orange, sante.Niveau);
        Assert.Equal("Échéance du 07/12 sous 5 jours ouvrés, avec 3 tâches ouvertes.", sante.Raison);
    }

    [Fact]
    public void Ecrit_tache_au_singulier()
    {
        var situation = Serein() with
        {
            Echeances = [new EcheanceProjet("Comité", J("2026-12-02"), TypeEcheance.Jalon, TachesOuvertes: 1)],
        };

        Assert.Equal("Échéance du 02/12 sous 5 jours ouvrés, avec 1 tâche ouverte.", Calcul.Evaluer(situation, Aujourdhui).Raison);
    }

    [Fact]
    public void Reste_vert_si_l_echeance_proche_n_a_plus_de_tache_ouverte()
    {
        var situation = Serein() with
        {
            Echeances = [new EcheanceProjet("Spécification lot 3", J("2026-12-07"), TypeEcheance.Jalon, TachesOuvertes: 0)],
        };

        Assert.Equal(NiveauSante.Vert, Calcul.Evaluer(situation, Aujourdhui).Niveau);
    }

    [Fact]
    public void Reste_vert_au_dela_de_5_jours_ouvres()
    {
        // 09/12 = 6 jours ouvrés après le 01/12.
        var situation = Serein() with
        {
            Echeances = [new EcheanceProjet("Atelier", J("2026-12-09"), TypeEcheance.Jalon, TachesOuvertes: 2)],
        };

        Assert.Equal(NiveauSante.Vert, Calcul.Evaluer(situation, Aujourdhui).Niveau);
    }

    [Fact]
    public void Tient_compte_des_conges_pour_juger_une_echeance_proche()
    {
        // Avec 3 jours de congé, le 09/12 n'est plus qu'à 3 jours ouvrés « utilisateur ».
        var calendrier = new CalendrierTravail(absences: [new Absence(J("2026-12-02"), J("2026-12-04"), TypeAbsence.Conge)]);
        var situation = Serein() with
        {
            Echeances = [new EcheanceProjet("Atelier", J("2026-12-09"), TypeEcheance.Jalon, TachesOuvertes: 2)],
        };

        Assert.Equal(NiveauSante.Orange, new CalculSante(calendrier).Evaluer(situation, Aujourdhui).Niveau);
    }

    // ---------- Livraisons bloquées (A12) ----------

    [Fact]
    public void Est_rouge_quand_une_livraison_est_bloquee_par_des_tests_KO()
    {
        var situation = Serein() with
        {
            LivraisonsBloquees = [new LivraisonBloquee("Livraison v2.3", ["T-11", "T-14"])],
        };

        var sante = Calcul.Evaluer(situation, Aujourdhui);

        Assert.Equal(NiveauSante.Rouge, sante.Niveau);
        Assert.Equal("Livraison v2.3 bloquée : 2 tests KO (T-11 et T-14).", sante.Raison);
    }

    [Fact]
    public void Formule_un_seul_test_KO()
    {
        var situation = Serein() with { LivraisonsBloquees = [new LivraisonBloquee("Lot 2", ["T-03"])] };

        Assert.Equal("Lot 2 bloquée : 1 test KO (T-03).", Calcul.Evaluer(situation, Aujourdhui).Raison);
    }

    // ---------- Relances (A7) ----------

    [Fact]
    public void Est_orange_quand_une_attente_client_depasse_le_delai_du_client()
    {
        var situation = Serein() with
        {
            Attentes = [new AttenteClient("Validation de la spécification Déclaration", J("2026-11-23"), DelaiJoursOuvres: 3)],
        };

        var sante = Calcul.Evaluer(situation, Aujourdhui);

        Assert.Equal(NiveauSante.Orange, sante.Niveau);
        Assert.Equal("Relance client en retard : validation de la spécification Déclaration attendue depuis 6 jours ouvrés.", sante.Raison);
    }

    [Fact]
    public void N_est_pas_en_retard_quand_le_delai_est_tout_juste_atteint()
    {
        // 26/11 → 01/12 = 3 jours ouvrés, délai de 3 : pas « au-delà ».
        var situation = Serein() with
        {
            Attentes = [new AttenteClient("Informations de classification", J("2026-11-26"), DelaiJoursOuvres: 3)],
        };

        Assert.Equal(NiveauSante.Vert, Calcul.Evaluer(situation, Aujourdhui).Niveau);
    }

    [Fact]
    public void Ignore_une_attente_reportee_ou_deja_relancee_aujourd_hui()
    {
        var reportee = new AttenteClient("Validation", J("2026-11-23"), 3, RepousseeJusquAu: J("2026-12-03"));
        var relancee = new AttenteClient("Compte rendu", J("2026-11-23"), 3, DerniereRelance: J("2026-12-01"));

        Assert.Equal(NiveauSante.Vert, Calcul.Evaluer(Serein() with { Attentes = [reportee, relancee] }, Aujourdhui).Niveau);
    }

    [Fact]
    public void Compte_l_attente_a_partir_de_la_derniere_relance()
    {
        // Relancé le 27/11 : 2 jours ouvrés seulement au 01/12.
        var attente = new AttenteClient("Validation", J("2026-11-20"), 3, DerniereRelance: J("2026-11-27"));

        Assert.Equal(NiveauSante.Vert, Calcul.Evaluer(Serein() with { Attentes = [attente] }, Aujourdhui).Niveau);
    }

    [Fact]
    public void Laisse_vieillir_l_attente_pendant_les_conges_de_l_utilisateur()
    {
        // A24 : congé du 24 au 30/11, l'attente client vieillit quand même.
        var calendrier = new CalendrierTravail(absences: [new Absence(J("2026-11-24"), J("2026-11-30"), TypeAbsence.Conge)]);
        var attente = new AttenteClient("Validation", J("2026-11-23"), 3);

        Assert.Equal(NiveauSante.Orange, new CalculSante(calendrier).Evaluer(Serein() with { Attentes = [attente] }, Aujourdhui).Niveau);
    }

    // ---------- Plusieurs causes (A9) ----------

    [Fact]
    public void Liste_toutes_les_causes_la_plus_grave_en_premier()
    {
        var situation = Serein() with
        {
            Budget = new BudgetProjet(100, 0, 90),
            LivraisonsBloquees = [new LivraisonBloquee("Livraison v2.3", ["T-14"])],
            Attentes = [new AttenteClient("Validation", J("2026-11-23"), 3)],
        };

        var sante = Calcul.Evaluer(situation, Aujourdhui);

        Assert.Equal(NiveauSante.Rouge, sante.Niveau);
        Assert.Equal(3, sante.Causes.Count);
        Assert.Equal(NiveauSante.Rouge, sante.Causes[0].Niveau);
        Assert.All(sante.Causes.Skip(1), c => Assert.Equal(NiveauSante.Orange, c.Niveau));
        Assert.Equal(
            "Rouge : livraison v2.3 bloquée : 1 test KO (T-14). Aussi : budget consommé à 90 % du prévu (90 j sur 100 j) ; relance client en retard : validation attendue depuis 6 jours ouvrés.",
            sante.InfoBulle);
    }

    // ---------- Tri par urgence (CDC §4) ----------

    [Fact]
    public void Trie_les_projets_du_plus_urgent_au_plus_serein()
    {
        var projets = new[]
        {
            (Nom: "Vert tôt", Niveau: NiveauSante.Vert, Echeance: (DateOnly?)J("2026-12-02")),
            (Nom: "Orange tard", Niveau: NiveauSante.Orange, Echeance: (DateOnly?)J("2026-12-20")),
            (Nom: "Rouge sans échéance", Niveau: NiveauSante.Rouge, Echeance: (DateOnly?)null),
            (Nom: "Rouge tôt", Niveau: NiveauSante.Rouge, Echeance: (DateOnly?)J("2026-12-04")),
            (Nom: "Orange tôt", Niveau: NiveauSante.Orange, Echeance: (DateOnly?)J("2026-12-07")),
        };

        var tries = projets
            .OrderBy(p => p, Comparer<(string Nom, NiveauSante Niveau, DateOnly? Echeance)>.Create(
                (a, b) => OrdreUrgence.Comparer(a.Niveau, a.Echeance, b.Niveau, b.Echeance)))
            .Select(p => p.Nom);

        Assert.Equal(["Rouge tôt", "Rouge sans échéance", "Orange tôt", "Orange tard", "Vert tôt"], tries);
    }
}

/// <summary>
/// Projets en run sans jalons : les tâches en retard comptent dans la santé (décision A28, réglable par projet).
/// </summary>
public class SanteTachesEnRetardTests
{
    private static DateOnly J(string iso) => DateOnly.Parse(iso);
    private static readonly DateOnly Aujourdhui = J("2026-12-01");
    private static readonly CalculSante Calcul = new(new CalendrierTravail());

    private static SituationProjet Run(params TacheOuverte[] taches) => new()
    {
        Budget = new BudgetProjet(40, 0, 10),
        Taches = taches,
    };

    [Fact]
    public void Passe_en_orange_avec_une_tache_en_retard()
    {
        var sante = Calcul.Evaluer(Run(new TacheOuverte("Corriger l'export CSV", J("2026-11-27"), Prioritaire: false)), Aujourdhui);

        Assert.Equal(NiveauSante.Orange, sante.Niveau);
        Assert.Equal("Tâche en retard : « Corriger l'export CSV », prévue le 27/11.", sante.Raison);
    }

    [Fact]
    public void Resume_plusieurs_taches_en_retard_par_la_plus_ancienne()
    {
        var sante = Calcul.Evaluer(Run(
            new TacheOuverte("Mettre à jour la doc", J("2026-11-30"), false),
            new TacheOuverte("Corriger l'export CSV", J("2026-11-25"), false),
            new TacheOuverte("Prévue demain", J("2026-12-02"), false),
            new TacheOuverte("Sans date", null, false)), Aujourdhui);

        Assert.Equal("2 tâches en retard, dont « Corriger l'export CSV » prévue le 25/11.", sante.Raison);
    }

    [Fact]
    public void Passe_en_rouge_avec_une_tache_prioritaire_en_retard()
    {
        var sante = Calcul.Evaluer(Run(
            new TacheOuverte("Incident de connexion", J("2026-11-30"), Prioritaire: true),
            new TacheOuverte("Évolution du filtre", J("2026-11-27"), Prioritaire: false)), Aujourdhui);

        Assert.Equal(NiveauSante.Rouge, sante.Niveau);
        Assert.Equal("Tâche prioritaire en retard : « Incident de connexion », prévue le 30/11.", sante.Raison);
        Assert.Equal(2, sante.Causes.Count);
    }

    [Fact]
    public void Ne_compte_pas_une_tache_due_aujourd_hui()
    {
        Assert.Equal(NiveauSante.Vert, Calcul.Evaluer(Run(new TacheOuverte("Pour ce soir", Aujourdhui, true)), Aujourdhui).Niveau);
    }

    [Fact]
    public void Se_desactive_projet_par_projet()
    {
        var situation = Run(new TacheOuverte("Incident", J("2026-11-30"), true)) with
        {
            Seuils = SeuilsSante.ParDefaut with { TachesEnRetard = false },
        };

        Assert.Equal(NiveauSante.Vert, Calcul.Evaluer(situation, Aujourdhui).Niveau);
    }
}
