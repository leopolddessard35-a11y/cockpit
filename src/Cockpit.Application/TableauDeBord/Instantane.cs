namespace Cockpit.Application.TableauDeBord;

// Miroir C# du contrat de l'interface (ui/src/pont/contrat.ts), sérialisé en camelCase par le pont WebView2.
// Un test vérifie que les noms de champs restent identiques des deux côtés.

public sealed record SanteVue(string Niveau, string Raison, string InfoBulle);

public sealed record EcheanceVue(string Date, string Libelle);

public sealed record LigneBudgetVue(string Libelle, decimal Prevu, decimal Consomme, decimal ResteAFaire);

public sealed record BudgetVue(
    decimal Prevu,
    decimal Consomme,
    decimal ResteAFaire,
    decimal Projection,
    decimal Ecart,
    int EcartPourcent,
    int Pourcentage,
    string Avenants,
    string? MajLe,
    IReadOnlyList<LigneBudgetVue> Lignes);

public sealed record EchangeVue(string Date, string Sens, string Objet, string Contact, string Nature, IReadOnlyList<string> Tickets);

public sealed record ProjetResumeVue(
    string Id,
    string Nom,
    string Client,
    string Mode,
    IReadOnlyList<string> Modules,
    SanteVue Sante,
    EcheanceVue? ProchaineEcheance,
    BudgetVue Budget,
    bool SuiviEnveloppe,
    string DepuisLundi,
    string Blocage,
    string ADecider,
    string Attente,
    IReadOnlyList<string> Decisions,
    IReadOnlyList<EchangeVue> Echanges);

public sealed record ActionVue(string Id, string Titre, string? ProjetId, string Type, string? Echeance, bool Faite);

public sealed record EcheanceProcheVue(string Date, string Libelle, string ProjetId, string Precision);

public sealed record JalonVue(string ProjetId, string Date, string Libelle, string Type);

public sealed record ScoreVue(int Echeance, int Anciennete, int Sante, int Client);

public sealed record RelanceVue(
    string Id,
    string ProjetId,
    string Contact,
    string Raison,
    string EnvoyeLe,
    int JoursAttente,
    string Niveau,
    int RelancesFaites,
    ScoreVue Score,
    string Brouillon,
    string Butoir);

public sealed record JourFerieVue(string Date, string Libelle);

/// <summary>
/// Une chose à faire autour d'une livraison (décision A49) : émettre le PV (« pv-a-emettre »), ou dire à la collègue de facturer
/// (« facturation »). <c>Copie</c> est le message à coller dans un mail à la collègue.
/// </summary>
public sealed record LivraisonVue(
    string JalonId, string ProjetId, string Projet, string Etat, string Libelle, string Message, string Depuis, int JoursOuvres, string? Devis, string Copie);

public sealed record InstantaneVue(
    string Aujourdhui,
    string DernierImport,
    IReadOnlyList<ProjetResumeVue> Projets,
    IReadOnlyList<ActionVue> Actions,
    IReadOnlyList<EcheanceProcheVue> Echeances,
    IReadOnlyList<JalonVue> Jalons,
    IReadOnlyList<RelanceVue> Relances,
    IReadOnlyList<LivraisonVue> Livraisons,
    IReadOnlyList<string> JoursOuvresAVenir,
    IReadOnlyList<JourFerieVue> Feries,
    string DebutFrise);
