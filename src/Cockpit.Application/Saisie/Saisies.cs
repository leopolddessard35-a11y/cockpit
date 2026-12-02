namespace Cockpit.Application.Saisie;

// Données saisies dans les formulaires (miroir de ui/src/pont/contrat.ts). Id null = création.

public sealed record SaisieProjet(
    Guid? Id,
    string Nom,
    Guid ClientId,
    string Methode,
    string Statut,
    decimal BudgetInitial,
    IReadOnlyList<string> MotsCles,
    string? LienClaude,
    int SeuilAlerte,
    int SeuilCritique,
    int JoursEcheanceProche,
    bool TachesEnRetard,
    string Mode = "",
    IReadOnlyList<string>? Modules = null);

public sealed record SaisieClient(Guid? Id, string Nom, IReadOnlyList<string> Domaines, int Poids, int DelaiRelance);

/// <param name="ConfirmerJourNonOuvre">Garder une date tombant un jour non ouvré, après l'avertissement (CDC §16).</param>
public sealed record SaisieJalon(Guid? Id, Guid ProjetId, string Libelle, DateOnly Date, string Type, bool Atteint, bool ConfirmerJourNonOuvre, string? Module = null,
    string? TypePv = null, Guid? DevisId = null, bool SansPv = false, bool Facturable = true);

/// <summary>Lot d'évolutions ou ligne budgétaire, en jours (décisions n° 5 et A31).</summary>
public sealed record SaisieLot(Guid? Id, Guid ProjetId, string Libelle, decimal Prevu, decimal Consomme, decimal ResteAFaire, string? Module = null, string? Etape = null, string? Etiquette = null);

public sealed record SaisieAvenant(Guid? Id, Guid ProjetId, string Libelle, decimal Jours, bool Signe, string Nature = "avenant", string? Numero = null, DateOnly? DateDevis = null, decimal? MontantEuros = null);

public sealed record SaisieTache(Guid? Id, Guid? ProjetId, string Titre, DateOnly? Echeance, string Priorite, bool Faite, bool ConfirmerJourNonOuvre, string? Module = null);

public sealed record SaisieReglages(string Nom, IReadOnlyList<string> Adresses, bool LundiPentecoteTravaille, bool FeriesAlsaceMoselle, string NomFacturation = "", string RangementAuto = "probables", bool IgnorerReponsesAutomatiques = true);

/// <summary>Test de recette (phase 2) : scénario, résultat attendu, rattaché à une livraison.</summary>
public sealed record SaisieTest(
    Guid? Id, Guid ProjetId, Guid? LivraisonId, string Titre, string Scenario, string ResultatAttendu, string ResultatObtenu, string? Exigence, string? VersionTestee);

/// <summary>Changement de statut d'un test : « a-preparer », « pret », « en-cours », « ok », « ko », « revalidation ».</summary>
public sealed record SaisieStatutTest(Guid TestId, string Statut, string? ResultatObtenu = null, string? VersionTestee = null);

/// <summary>Déclare une livraison prête ; <c>Forcer</c> exige un motif consigné quand des tests sont KO ou non joués. <c>Annuler</c> retire l'état prêt.</summary>
public sealed record SaisieLivraisonPrete(Guid JalonId, bool Forcer = false, string? Motif = null, bool Annuler = false);

/// <summary>Avancement du PV d'une livraison : « pv-envoye », « pv-signe », « facturation-demandee » ou « retour » (annule la dernière étape).</summary>
public sealed record SaisieLivraison(Guid JalonId, string Etape, DateOnly? Date = null, string? Numero = null);

public sealed record SaisieAbsence(Guid? Id, DateOnly Debut, DateOnly Fin, string Type, bool DebutApresMidi, bool FinMidi);

/// <summary>
/// Résultat d'une saisie : message de confirmation, ou avertissement à confirmer (date non ouvrée),
/// avec la date proposée à la place.
/// </summary>
public sealed record ResultatSaisie(string Message, string? Id = null, string? Avertissement = null, string? DateProposee = null)
{
    public bool Enregistre => Avertissement is null;
}

/// <summary>Saisie refusée : message clair, sans reproche, avec l'action à faire ; champ concerné pour l'afficher à côté.</summary>
public sealed class SaisieInvalideException(string message, string? champ = null) : Exception(message)
{
    public string? Champ { get; } = champ;
}
