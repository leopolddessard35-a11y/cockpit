using Cockpit.Domain.Projets;

namespace Cockpit.Domain.Import;

public enum EtatImport
{
    Actif,
    Annule,
}

/// <summary>Import journalisé et annulable en bloc pendant 30 jours (CDC §3).</summary>
public sealed record Import : IEntite
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required DateTimeOffset Date { get; init; }
    public required string NomFichier { get; init; }
    public required string EmpreinteOriginal { get; init; }
    public int Nouveaux { get; init; }
    public int Doublons { get; init; }
    public EtatImport Etat { get; init; } = EtatImport.Actif;

    /// <summary>« 12 nouveaux, 3 doublons » (CDC §15).</summary>
    public string CompteRendu =>
        $"{Nouveaux} {(Nouveaux > 1 ? "nouveaux" : "nouveau")}, {Doublons} {(Doublons > 1 ? "doublons" : "doublon")}";
}

public enum TypeAction
{
    CreerTache,
    OuvrirAttente,
    AjouterJalon,
    MettreAJourBudget,
    ImporterTickets,
    CloreAttente,
    Archiver,

    /// <summary>Enregistre le devis lu dans un document (numéro, jours, montant), sans doublon de numéro (décision A50).</summary>
    EnregistrerDevis,

    /// <summary>Relie un PV lu à sa livraison et le marque envoyé ou signé (décision A50).</summary>
    AssocierPv,
}

/// <summary>Action proposée à la validation d'un élément ; l'utilisateur la garde ou la retire.</summary>
/// <param name="Type">Nature de l'action.</param>
/// <param name="Libelle">Texte affiché (« Créer la tâche … pour le 03/12 »).</param>
/// <param name="Echeance">Échéance proposée, s'il y en a une.</param>
/// <param name="Titre">Titre de la tâche ou du jalon à créer.</param>
/// <param name="CibleId">Entité visée (attente à clore).</param>
public sealed record ActionSuggeree(
    TypeAction Type, string Libelle, DateOnly? Echeance = null, string? Titre = null, Guid? CibleId = null,
    IReadOnlyDictionary<string, string>? Donnees = null);

public enum EtatElement
{
    AValider,
    Valide,
    Ignore,
}

/// <summary>Trace d'un effet de validation, pour l'annuler : entité créée (avant = null) ou modifiée (avant = JSON).</summary>
public sealed record Effet(string TypeEntite, Guid Id, string? AvantJson);

/// <summary>Élément de la boîte d'entrée : contenu lu, proposition de classement, actions suggérées (CDC §3).</summary>
public sealed record ElementBoite : IEntite
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ImportId { get; init; }
    public required ContenuImporte Contenu { get; init; }
    public required string Empreinte { get; init; }
    public required string EmpreinteOriginal { get; init; }
    public Sens Sens { get; init; }
    public required Guid FilId { get; init; }
    public required Proposition Proposition { get; init; }
    public IReadOnlyList<ActionSuggeree> Actions { get; init; } = [];

    /// <summary>Case « J'attends une réponse » pré-cochée si une demande a été détectée dans un mail envoyé (CDC §7).</summary>
    public bool AttenteProposee { get; init; }
    public string ResumeTableau { get; init; } = "";
    public EtatElement Etat { get; init; } = EtatElement.AValider;
    public Guid? ProjetRetenu { get; init; }
    public DateTimeOffset? TraiteLe { get; init; }
    public IReadOnlyList<Effet> Effets { get; init; } = [];

    /// <summary>Classé sans question parce que le projet est nommé dans l'objet ; aucune action n'a été créée.</summary>
    public bool RangeAutomatiquement { get; init; }

    /// <summary>Nature du mail (demande, question, réponse, information…), reconnue à l'import (décision A57).</summary>
    public NatureMail? Nature { get; init; }

    /// <summary>Tickets Jira cités (« AMS-214 »).</summary>
    public IReadOnlyList<string> Tickets { get; init; } = [];

    /// <summary>Mail daté d'avant le mois dernier : rangé sans action, hors de la vue du jour (décision A57).</summary>
    public bool Archive { get; init; }
}
