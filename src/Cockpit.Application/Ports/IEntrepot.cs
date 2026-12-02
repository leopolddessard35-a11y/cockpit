using Cockpit.Domain.Projets;

namespace Cockpit.Application.Ports;

/// <summary>
/// Stockage local des entités. Chaque écriture est consignée champ par champ dans le journal d'opérations ;
/// les suppressions sont logiques et récupérables 30 jours (CDC §9).
/// </summary>
public interface IEntrepot
{
    /// <summary>Exécute un ensemble d'écritures d'un seul tenant : tout ou rien.</summary>
    void EnTransaction(Action ecritures);

    /// <summary>Crée ou met à jour l'entité.</summary>
    void Enregistrer<T>(T entite) where T : class, IEntite;

    T? Lire<T>(Guid id) where T : class, IEntite;

    /// <summary>Entités non supprimées du type.</summary>
    IReadOnlyList<T> Lister<T>() where T : class, IEntite;

    /// <summary>Entités non supprimées rattachées à un projet (propriété <c>ProjetId</c>), par index.</summary>
    IReadOnlyList<T> ListerParProjet<T>(Guid projetId) where T : class, IEntite;

    void Supprimer<T>(Guid id) where T : class, IEntite;

    void Restaurer<T>(Guid id) where T : class, IEntite;

    /// <summary>Forme sérialisée, pour garder l'état « avant » d'une modification annulable.</summary>
    string Serialiser<T>(T entite) where T : class, IEntite;

    T Deserialiser<T>(string json) where T : class, IEntite;

    // Index de déduplication (CDC §3)
    Guid? ElementParEmpreinte(string empreinte);
    void IndexerEmpreinte(string empreinte, Guid elementId, Guid importId);
    void RetirerEmpreinte(string empreinte);

    // Index des fils (CDC §7)
    Guid? FilParMessageId(string messageIdNormalise);
    Guid? FilParObjet(string cleObjet);
    void IndexerFil(Guid filId, string? messageIdNormalise, string cleObjet);

    /// <summary>Indexe un texte pour la recherche plein texte.</summary>
    void IndexerTexte(string entite, Guid id, string texte, bool nouveau = false);

    /// <summary>Recherche plein texte, insensible aux accents et à la casse.</summary>
    IReadOnlyList<TrouveRecherche> Rechercher(string saisie, int limite = 30);
}

/// <summary>Résultat de recherche : entité trouvée et extrait, mots trouvés entre crochets.</summary>
public sealed record TrouveRecherche(string Entite, Guid Id, string Extrait);

/// <summary>Coffre des originaux et pièces jointes, stockés chiffrés une seule fois par empreinte (CDC §8).</summary>
public interface ICoffreFichiers
{
    /// <summary>Dépose le contenu et renvoie son empreinte ; sans effet s'il est déjà présent.</summary>
    string Deposer(byte[] contenu);

    byte[] Lire(string empreinte);

    bool Contient(string empreinte);
}

/// <summary>Heure courante, remplaçable dans les tests.</summary>
public interface IHorloge
{
    DateTimeOffset Maintenant { get; }

    /// <summary>Jour courant dans le fuseau de l'utilisateur.</summary>
    DateOnly Aujourdhui => DateOnly.FromDateTime(Maintenant.DateTime);

    /// <summary>Date et heure ramenées au fuseau de l'utilisateur (pas à celui de la machine qui exécute).</summary>
    DateTimeOffset EnHeureLocale(DateTimeOffset instant) => instant.ToOffset(Maintenant.Offset);

    /// <summary>Jour d'un instant, dans le fuseau de l'utilisateur.</summary>
    DateOnly JourLocal(DateTimeOffset instant) => DateOnly.FromDateTime(EnHeureLocale(instant).DateTime);
}
