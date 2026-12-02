using Cockpit.Domain.Projets;

namespace Cockpit.Domain.Recette;

/// <summary>Cycle de vie d'un test de recette (CDC §5) : à préparer, prêt, en cours, puis OK ou KO ; un KO corrigé repasse en revalidation.</summary>
public enum StatutTest
{
    APreparer,
    Pret,
    EnCours,
    Ok,
    Ko,
    Revalidation,
}

/// <summary>Cas de recette lié à une livraison (et, si besoin, à une exigence). Un test KO crée une tâche de correction (CDC §5).</summary>
public sealed record TestRecette : IEntite
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ProjetId { get; init; }

    /// <summary>Livraison (jalon) que ce test conditionne ; <c>null</c> : test pas encore rattaché.</summary>
    public Guid? LivraisonId { get; init; }
    public required string Titre { get; init; }
    public string Scenario { get; init; } = "";
    public string ResultatAttendu { get; init; } = "";
    public string ResultatObtenu { get; init; } = "";

    /// <summary>Exigence fonctionnelle couverte (texte libre : numéro de ticket, intitulé).</summary>
    public string? Exigence { get; init; }
    public string? VersionTestee { get; init; }
    public StatutTest Statut { get; init; } = StatutTest.APreparer;
    public Guid? TacheCorrectionId { get; init; }
    public DateOnly? MajLe { get; init; }
}

/// <summary>Transitions autorisées d'un test. Les autres sont refusées avec un message qui dit quoi faire.</summary>
public static class CycleTest
{
    private static readonly Dictionary<StatutTest, StatutTest[]> Autorisees = new()
    {
        [StatutTest.APreparer] = [StatutTest.Pret],
        [StatutTest.Pret] = [StatutTest.EnCours, StatutTest.APreparer],
        [StatutTest.EnCours] = [StatutTest.Ok, StatutTest.Ko, StatutTest.Pret],
        [StatutTest.Ko] = [StatutTest.Revalidation],
        [StatutTest.Revalidation] = [StatutTest.Ok, StatutTest.Ko],
        [StatutTest.Ok] = [StatutTest.EnCours],
    };

    public static bool Autorisee(StatutTest de, StatutTest vers) => de == vers || Autorisees[de].Contains(vers);

    public static IReadOnlyList<StatutTest> Suivants(StatutTest de) => Autorisees[de];

    public static string Libelle(StatutTest s) => s switch
    {
        StatutTest.APreparer => "À préparer",
        StatutTest.Pret => "Prêt",
        StatutTest.EnCours => "En cours",
        StatutTest.Ok => "OK",
        StatutTest.Ko => "KO",
        _ => "Revalidation",
    };

    /// <summary>Message d'une transition refusée : ce qu'il faut faire à la place.</summary>
    public static string Refus(StatutTest de, StatutTest vers) => de switch
    {
        StatutTest.Ko => $"Un test KO ne devient pas « {Libelle(vers)} » directement : corriger d'abord (la tâche de correction), puis le passer en revalidation.",
        StatutTest.APreparer => $"Un test à préparer ne peut pas passer à « {Libelle(vers)} » : le marquer d'abord « Prêt ».",
        StatutTest.Pret => $"Un test prêt ne peut pas passer à « {Libelle(vers)} » : le démarrer d'abord (« En cours »).",
        StatutTest.Ok => $"Un test OK ne peut pas passer à « {Libelle(vers)} » : le rejouer d'abord (« En cours »).",
        _ => $"Cette transition (« {Libelle(de)} » vers « {Libelle(vers)} ») n'est pas permise.",
    };
}

/// <summary>Jauge de préparation d'une livraison : tests OK sur tests prévus (« 14 sur 18 »).</summary>
public sealed record Preparation(int Prevus, int Ok, int Ko, int NonJoues)
{
    /// <summary>Aucun obstacle : pas de test, ou tous OK. Un test KO ou non joué empêche de déclarer la livraison prête sans forcer.</summary>
    public bool SansObstacle => Ko == 0 && NonJoues == 0;

    public string Jauge => Prevus == 0 ? "aucun test prévu" : $"{Ok} sur {Prevus} tests OK";

    public static Preparation De(IEnumerable<TestRecette> tests)
    {
        ArgumentNullException.ThrowIfNull(tests);
        var liste = tests.ToList();
        var ok = liste.Count(t => t.Statut == StatutTest.Ok);
        var ko = liste.Count(t => t.Statut == StatutTest.Ko);
        return new Preparation(liste.Count, ok, ko, liste.Count - ok - ko);
    }

    /// <summary>Pourquoi on ne peut pas déclarer la livraison prête sans forcer, ou <c>null</c> s'il n'y a pas d'obstacle.</summary>
    public string? Obstacle(string livraison)
    {
        if (SansObstacle)
        {
            return null;
        }

        var parties = new List<string>();
        if (Ko > 0)
        {
            parties.Add($"{Ko} {(Ko > 1 ? "tests KO" : "test KO")}");
        }

        if (NonJoues > 0)
        {
            parties.Add($"{NonJoues} {(NonJoues > 1 ? "tests non joués" : "test non joué")}");
        }

        return $"« {livraison} » ne peut pas être prête : {string.Join(" et ", parties)}. Corriger et rejouer ces tests, ou forcer en indiquant un motif.";
    }
}
