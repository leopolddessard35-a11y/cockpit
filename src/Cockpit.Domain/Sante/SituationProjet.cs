namespace Cockpit.Domain.Sante;

/// <summary>Seuils de l'indicateur de santé, paramétrables par projet (CDC §4).</summary>
/// <param name="BudgetAlerte">Au-delà : orange (85 % par défaut).</param>
/// <param name="BudgetCritique">Au-delà : rouge (100 % par défaut).</param>
/// <param name="JoursEcheanceProche">Échéance « proche » en jours ouvrés (5 par défaut).</param>
/// <param name="TachesEnRetard">Les tâches en retard comptent : orange, ou rouge si prioritaire (décision A28).</param>
public sealed record SeuilsSante(decimal BudgetAlerte = 0.85m, decimal BudgetCritique = 1.00m, int JoursEcheanceProche = 5, bool TachesEnRetard = true)
{
    public static SeuilsSante ParDefaut { get; } = new();
}

/// <summary>Budget d'un projet, en jours (décision n° 5).</summary>
public sealed record BudgetProjet(decimal PrevuInitial, decimal AvenantsSignes, decimal Consomme)
{
    /// <summary>Prévu = budget initial + avenants signés (décision A8).</summary>
    public decimal Prevu => PrevuInitial + AvenantsSignes;

    /// <summary>Part consommée du prévu, ou <c>null</c> tant qu'aucun prévu n'est saisi.</summary>
    public decimal? Ratio => Prevu > 0 ? Consomme / Prevu : null;
}

public enum TypeEcheance
{
    Jalon,
    Livraison,
}

/// <summary>Jalon ou livraison daté du projet (décision A6).</summary>
public sealed record EcheanceProjet(string Libelle, DateOnly Date, TypeEcheance Type, int TachesOuvertes, bool Atteinte = false);

/// <summary>Livraison non livrée comportant au moins un test KO, même si elle a été forcée (décision A12).</summary>
public sealed record LivraisonBloquee(string Nom, IReadOnlyList<string> TestsKo);

/// <summary>Élément attendu d'un client, validé par l'utilisateur (CDC §7).</summary>
/// <param name="Attendu">Ce qui est attendu, par exemple « Validation de la spécification ».</param>
/// <param name="EnvoyeLe">Date d'envoi de la demande d'origine.</param>
/// <param name="DelaiJoursOuvres">Délai de réponse du client (3 jours ouvrés par défaut).</param>
/// <param name="DerniereRelance">Date de la dernière relance faite : l'ancienneté repart de là.</param>
/// <param name="RepousseeJusquAu">Report demandé par l'utilisateur.</param>
public sealed record AttenteClient(
    string Attendu,
    DateOnly EnvoyeLe,
    int DelaiJoursOuvres,
    DateOnly? DerniereRelance = null,
    DateOnly? RepousseeJusquAu = null);

/// <summary>Tâche non terminée, pour juger les retards (projets en run sans jalons, décision A28).</summary>
public sealed record TacheOuverte(string Titre, DateOnly? Echeance, bool Prioritaire);

/// <summary>Tout ce qu'il faut savoir d'un projet pour juger sa santé un jour donné.</summary>
public sealed record SituationProjet
{
    public BudgetProjet Budget { get; init; } = new(0, 0, 0);
    public IReadOnlyList<EcheanceProjet> Echeances { get; init; } = [];
    public IReadOnlyList<LivraisonBloquee> LivraisonsBloquees { get; init; } = [];
    public IReadOnlyList<AttenteClient> Attentes { get; init; } = [];
    public IReadOnlyList<TacheOuverte> Taches { get; init; } = [];
    public SeuilsSante Seuils { get; init; } = SeuilsSante.ParDefaut;
}
