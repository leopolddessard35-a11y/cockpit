namespace Cockpit.Domain.Import;

/// <summary>Origine d'un élément déposé dans la boîte d'entrée (CDC §3, §13, §14).</summary>
public enum TypeSource
{
    Mail,
    Calendrier,
    Capture,
    Tableur,
    TexteColle,
    SyntheseClaude,

    /// <summary>Devis ou PV (Word, PDF) : texte lu en local, analysé comme document contractuel (décision A50).</summary>
    Document,
}

/// <summary>Adresse de messagerie.</summary>
public sealed record Adresse(string Nom, string Email)
{
    public string EmailNormalise => Email.Trim().ToLowerInvariant();

    /// <summary>Domaine en minuscules (« cordier-logistique.example »), vide si l'adresse est mal formée.</summary>
    public string Domaine
    {
        get
        {
            var i = EmailNormalise.LastIndexOf('@');
            return i < 0 ? "" : EmailNormalise[(i + 1)..];
        }
    }

    public override string ToString() => string.IsNullOrWhiteSpace(Nom) ? Email : $"{Nom} <{Email}>";
}

/// <summary>Pièce jointe lue, identifiée par l'empreinte de son contenu (stockée une seule fois, CDC §8).</summary>
public sealed record PieceJointe(string Nom, long Taille, string Empreinte);

/// <summary>Réunion lue dans une invitation .ics (CDC §3).</summary>
public sealed record Reunion(DateTimeOffset Debut, DateTimeOffset? Fin, string? Lieu);

/// <summary>Données tabulaires lues dans un .csv ou un .xlsx (budgets, plannings).</summary>
public sealed record Tableau(IReadOnlyList<string> Colonnes, IReadOnlyList<IReadOnlyList<string>> Lignes);

/// <summary>
/// Contenu lu par un lecteur de fichier (mail, invitation, capture, tableur, texte collé), avant classement.
/// L'original reste intact ; ceci n'en est que la lecture (CDC §3, §9).
/// </summary>
public sealed record ContenuImporte
{
    public required TypeSource Source { get; init; }
    public string? NomFichier { get; init; }
    public string? MessageId { get; init; }
    public string? InReplyTo { get; init; }
    public IReadOnlyList<string> References { get; init; } = [];
    public Adresse? De { get; init; }
    public IReadOnlyList<Adresse> A { get; init; } = [];
    public IReadOnlyList<Adresse> Cc { get; init; } = [];
    public DateTimeOffset? Date { get; init; }
    public string Objet { get; init; } = "";
    public string Corps { get; init; } = "";
    public IReadOnlyList<PieceJointe> PiecesJointes { get; init; } = [];

    /// <summary>Empreinte des octets du fichier, pour les contenus sans identifiant de message (captures, tableurs).</summary>
    public string? EmpreinteFichier { get; init; }

    public Reunion? Reunion { get; init; }
    public Tableau? Tableau { get; init; }

    /// <summary>
    /// Dossier d'où vient le mail, dans votre messagerie (« ACF », « ACF\JIRA INT ») : c'est le sous-dossier du dépôt où vous l'avez glissé.
    /// Votre classement par dossier est le signal le plus fiable (décision A59).
    /// </summary>
    public string? Dossier { get; init; }

    /// <summary>Réponse automatique d'absence, à ignorer pour la clôture d'une attente (CDC §7).</summary>
    public bool ReponseAutomatique { get; init; }
}
