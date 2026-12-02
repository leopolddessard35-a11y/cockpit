using Cockpit.Domain.Import;
using Cockpit.Domain.Sante;

namespace Cockpit.Domain.Projets;

/// <summary>Toute entité porte un identifiant global (UUID), pour fusionner sans collision entre appareils (CDC §9).</summary>
public interface IEntite
{
    Guid Id { get; }
}

/// <summary>Client : domaines de messagerie, poids pour le score de relance, délai de relance (CDC §7, §9).</summary>
public sealed record Client : IEntite
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Nom { get; init; }
    public IReadOnlyList<string> Domaines { get; init; } = [];

    /// <summary>Poids du client, de 1 à 5 (3 par défaut).</summary>
    public int Poids { get; init; } = 3;

    /// <summary>Délai de réponse attendu, en jours ouvrés (3 par défaut, CDC §7).</summary>
    public int DelaiRelanceJoursOuvres { get; init; } = 3;
}

public sealed record Contact : IEntite
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ClientId { get; init; }
    public required string Nom { get; init; }
    public required string Email { get; init; }
}

/// <summary>Mode du projet, dans le vocabulaire de l'utilisateur (décision A32).</summary>
public enum ModeProjet
{
    NonPrecise,

    /// <summary>Support et évolutions d'une application en service.</summary>
    Run,

    /// <summary>Déploiement ou construction.</summary>
    Build,
}

public enum StatutProjet
{
    Actif,
    Termine,
    Archive,
}

/// <summary>Projet, unité centrale de Cockpit (CDC §2, §9). Méthode « Libre » en phase 1 (CDC §17).</summary>
public sealed record Projet : IEntite
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Nom { get; init; }
    public required Guid ClientId { get; init; }
    public StatutProjet Statut { get; init; } = StatutProjet.Actif;
    public string Methode { get; init; } = "Libre";
    public ModeProjet Mode { get; init; } = ModeProjet.NonPrecise;

    /// <summary>
    /// Modules du projet (par exemple « AMS » et « PIFI » pour ACF). Jalons, lots et tâches peuvent
    /// être rattachés à l'un d'eux (décision A32).
    /// </summary>
    public IReadOnlyList<string> Modules { get; init; } = [];

    /// <summary>Budget initial en jours (décision n° 5).</summary>
    public decimal BudgetInitial { get; init; }
    public SeuilsSante Seuils { get; init; } = SeuilsSante.ParDefaut;

    /// <summary>Mots-clés qui aident à proposer ce projet lors d'un import.</summary>
    public IReadOnlyList<string> MotsCles { get; init; } = [];

    /// <summary>Lien vers le projet Claude correspondant (CDC §13).</summary>
    public string? LienClaude { get; init; }
}

public sealed record Jalon : IEntite
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ProjetId { get; init; }
    public required string Libelle { get; init; }
    public required DateOnly Date { get; init; }
    public TypeEcheance Type { get; init; } = TypeEcheance.Jalon;
    public bool Atteint { get; init; }
    public string? Module { get; init; }

    // ----- Livraison, PV et facturation (décision A49) : voir Cockpit.Domain.Livraisons -----

    /// <summary>Type de PV si l'on ne veut pas de celui que le libellé laisse supposer ; <c>null</c> : déduit du libellé.</summary>
    public Livraisons.TypePv? TypePv { get; init; }

    /// <summary>Cette livraison n'appelle pas de PV (exception à la règle « livraison = PV »).</summary>
    public bool SansPv { get; init; }

    /// <summary>La livraison donne lieu à facturation (le plus souvent) ; décocher pour une livraison non facturée.</summary>
    public bool Facturable { get; init; } = true;

    /// <summary>Devis dont cette livraison relève.</summary>
    public Guid? DevisId { get; init; }

    public DateOnly? PvEnvoyeLe { get; init; }
    public DateOnly? PvSigneLe { get; init; }
    public string? PvNumero { get; init; }

    /// <summary>Empreinte du PV signé rangé dans le coffre, s'il a été importé.</summary>
    public string? PvFichier { get; init; }

    /// <summary>Jour où la facturation a été demandée à la collègue qui s'en charge.</summary>
    public DateOnly? FacturationDemandeeLe { get; init; }

    // ----- Préparation de la livraison : recette et verrouillage (phase 2, décision A51) -----

    /// <summary>La livraison est déclarée prête : tous ses tests sont OK, ou l'utilisateur a forcé avec un motif.</summary>
    public DateOnly? PretLe { get; init; }

    /// <summary>Motif consigné quand la livraison a été déclarée prête malgré des tests KO ou non joués.</summary>
    public string? ForcageMotif { get; init; }
}

/// <summary>Ligne budgétaire en jours, datée pour signaler une donnée périmée (CDC §4).</summary>
/// <summary>
/// Étape d'un lot d'évolutions dans le process : le client regroupe ses souhaits, l'équipe estime en interne,
/// l'estimation est transmise au client pour validation, puis un devis est transmis et signé (décision A41).
/// </summary>
public enum EtapeLot
{
    SouhaitsRegroupes,
    EstimationInterne,
    EstimationAValider,
    DevisTransmis,
    DevisSigne,
}

public sealed record LigneBudgetaire : IEntite
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ProjetId { get; init; }
    public required string Libelle { get; init; }
    public decimal Prevu { get; init; }
    public decimal Consomme { get; init; }
    public decimal ResteAFaire { get; init; }
    public required DateOnly MajLe { get; init; }
    public string? Module { get; init; }

    /// <summary>Étape du lot d'évolutions ; un lot saisi avant cette décision est réputé signé, donc en cours de consommation.</summary>
    public EtapeLot Etape { get; init; } = EtapeLot.DevisSigne;

    /// <summary>Étiquette Jira qui regroupe les tickets du lot (« RSF_2027-1 ») : elle permet de compter ses tickets (décision A43).</summary>
    public string? Etiquette { get; init; }
}

/// <summary>Budget en plus du contrat initial : devis ou avenant (vocabulaire de l'utilisateur, décision A34).</summary>
public enum NatureAvenant
{
    Avenant,
    Devis,
}

public sealed record Avenant : IEntite
{
    public NatureAvenant Nature { get; init; } = NatureAvenant.Avenant;
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ProjetId { get; init; }
    public required string Libelle { get; init; }
    public decimal Jours { get; init; }
    public bool Signe { get; init; }

    // ----- Devis normé (décision A49) -----

    /// <summary>Numéro porté par le devis (« D-2026-014 ») : c'est lui que les PV rappellent.</summary>
    public string? Numero { get; init; }
    public DateOnly? DateDevis { get; init; }
    public decimal? MontantEuros { get; init; }

    /// <summary>Empreinte du devis rangé dans le coffre, s'il a été importé.</summary>
    public string? Fichier { get; init; }
}

public enum Priorite
{
    Haute,
    Normale,
    Basse,
}

/// <summary>Type d'élément à faire (CDC §5). Tests et livraisons détaillés en phase 2.</summary>
public enum TypeElement
{
    Tache,
    Test,
    Livraison,
}

/// <summary>Action à faire : un titre suffit, le reste se complète plus tard (CDC §5).</summary>
public sealed record Tache : IEntite
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid? ProjetId { get; init; }
    public required string Titre { get; init; }
    public TypeElement Type { get; init; } = TypeElement.Tache;
    public DateOnly? Echeance { get; init; }
    public Priorite Priorite { get; init; } = Priorite.Normale;
    public bool Faite { get; init; }
    public DateOnly? FaiteLe { get; init; }
    public Guid? EchangeSourceId { get; init; }
    public string? Responsable { get; init; }

    /// <summary>Référence du ticket d'origine (« SUP-15 », « 4512 ») : un réimport met la tâche à jour (décision A29).</summary>
    public string? ReferenceExterne { get; init; }

    /// <summary>Test de recette en échec dont cette tâche est la correction : quand elle est faite, le test passe en revalidation (décision A51).</summary>
    public Guid? TestId { get; init; }

    /// <summary>Statut lu dans l'outil de tickets, affiché tel quel.</summary>
    public string? StatutExterne { get; init; }
    public string? Module { get; init; }

    /// <summary>Étiquettes du ticket d'origine ; l'une d'elles peut désigner un lot d'évolutions (décision A43).</summary>
    public IReadOnlyList<string> Etiquettes { get; init; } = [];
}

public enum TypeEchange
{
    Mail,
    Capture,
    Reunion,
    Tableur,
    TexteColle,
}

/// <summary>Échange rattaché à un projet après validation ; l'original reste dans le coffre, intact (CDC §9).</summary>
public sealed record Echange : IEntite
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ProjetId { get; init; }
    public required TypeEchange Type { get; init; }
    public Sens Sens { get; init; }
    public DateTimeOffset? Date { get; init; }
    public Adresse? Expediteur { get; init; }
    public IReadOnlyList<Adresse> Destinataires { get; init; } = [];
    public string Objet { get; init; } = "";
    public string Texte { get; init; } = "";
    public required string Empreinte { get; init; }
    public required Guid FilId { get; init; }
    public string? MessageId { get; init; }
    public required Guid ImportId { get; init; }
    public required string EmpreinteOriginal { get; init; }
    public string? NomFichier { get; init; }
    public IReadOnlyList<PieceJointe> PiecesJointes { get; init; } = [];

    /// <summary>Tickets Jira cités par l'échange (« AMS-214 »), pour le retrouver depuis sa tâche (décision A57).</summary>
    public IReadOnlyList<string> Tickets { get; init; } = [];

    /// <summary>Nature reconnue du mail : « Demande », « Question », « Notification Jira »…</summary>
    public string? Nature { get; init; }
}

/// <summary>Attente de réponse d'un client, ouverte seulement après validation de l'utilisateur (CDC §7).</summary>
public sealed record Attente : IEntite
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ProjetId { get; init; }
    /// <summary>Échange d'origine ; absent pour une attente née d'un ticket livré (décision A40).</summary>
    public Guid? EchangeId { get; init; }
    public required string Attendu { get; init; }
    public required DateOnly EnvoyeLe { get; init; }
    public Adresse? Contact { get; init; }
    public DateOnly? Butoir { get; init; }
    public bool Close { get; init; }
    public DateOnly? DerniereRelance { get; init; }
    public DateOnly? RepousseeJusquAu { get; init; }

    /// <summary>Référence du ticket dont le client doit valider la livraison (Jira, GLPI…).</summary>
    public string? ReferenceExterne { get; init; }

    /// <summary>Lot d'évolutions dont l'estimation ou le devis attend le client : elle se ferme avec l'étape (décision A43).</summary>
    public Guid? LotId { get; init; }

    /// <summary>Livraison dont le PV attend la signature du client : elle se ferme quand le PV est signé (décision A49).</summary>
    public Guid? JalonId { get; init; }
}

/// <summary>
/// Profil et réglages de l'utilisateur : nom (signature des brouillons), adresses d'expédition
/// (envoyé ou reçu, domaine interne), options du calendrier (CDC §7, §16).
/// </summary>
public sealed record Profil : IEntite
{
    public static readonly Guid IdUnique = new("00000000-0000-0000-0000-000000000001");

    public Guid Id { get; init; } = IdUnique;
    public string Nom { get; init; } = "";
    public IReadOnlyList<string> Adresses { get; init; } = [];
    public bool LundiPentecoteTravaille { get; init; }
    public bool FeriesAlsaceMoselle { get; init; }

    /// <summary>Heure du rappel « Importer les mails du matin » (9 h par défaut, décision A43).</summary>
    public TimeOnly HeureRappelImport { get; init; } = new(9, 0);

    /// <summary>Collègue à prévenir pour facturer une fois le PV signé (« Julie »), cité dans les rappels (décision A49).</summary>
    public string NomFacturation { get; init; } = "";

    /// <summary>Jusqu'où les mails sont rangés sans validation à l'import (décision A54).</summary>
    public NiveauRangement RangementAuto { get; init; } = NiveauRangement.Probables;

    /// <summary>Les réponses automatiques (absence, accusé de réception) sont ignorées à l'import.</summary>
    public bool IgnorerReponsesAutomatiques { get; init; } = true;
}

/// <summary>Préréglages de méthode (CDC §17). En phase 1, seul « Libre » est actif.</summary>
public static class Methodes
{
    public const string Libre = "Libre";
    public const string CycleEnV = "Cycle en V";
    public const string Agile = "Agile";
    public const string Kanban = "Kanban";

    /// <summary>Méthodes proposées, dans l'ordre d'affichage, avec la phase où elles deviennent actives.</summary>
    public static readonly IReadOnlyList<(string Nom, int Phase)> Toutes =
        [(Libre, 1), (Kanban, 2), (CycleEnV, 2), (Agile, 2)];
}
