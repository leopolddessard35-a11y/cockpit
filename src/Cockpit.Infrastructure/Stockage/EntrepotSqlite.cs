using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Cockpit.Application.Ports;
using Cockpit.Domain.Journal;
using Cockpit.Domain.Projets;

namespace Cockpit.Infrastructure.Stockage;

/// <summary>
/// Entrepôt des entités dans la base chiffrée. Chaque entité est stockée en JSON ; chaque création ou
/// modification écrit dans le journal d'opérations les seuls champs qui changent (CDC §8, §9).
/// </summary>
public sealed class EntrepotSqlite(BaseLocale @base, HorlogeHybride horlogeJournal, IHorloge horloge) : IEntrepot
{
    /// <summary>Durée pendant laquelle un élément supprimé reste récupérable (CDC §9).</summary>
    public static readonly TimeSpan DureeCorbeille = TimeSpan.FromDays(30);

    public static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = false,
    };

    private readonly BaseLocale _base = @base ?? throw new ArgumentNullException(nameof(@base));
    private readonly HorlogeHybride _horlogeJournal = horlogeJournal ?? throw new ArgumentNullException(nameof(horlogeJournal));
    private readonly IHorloge _horloge = horloge ?? throw new ArgumentNullException(nameof(horloge));

    public void EnTransaction(Action ecritures) => _base.EnTransaction(ecritures);

    public void Enregistrer<T>(T entite) where T : class, IEntite
    {
        ArgumentNullException.ThrowIfNull(entite);
        var type = NomType<T>();
        var nouveau = JsonSerializer.SerializeToNode(entite, Json)!.AsObject();
        var maintenant = Instant();

        _base.EnTransaction(() =>
        {
            var existant = LireBrut(type, entite.Id, inclureSupprimes: true);
            var avant = existant is null ? new JsonObject() : JsonNode.Parse(existant.Value.Donnees)!.AsObject();
            foreach (var (champ, valeur) in nouveau)
            {
                var texte = valeur?.ToJsonString(Json);
                if (!avant.TryGetPropertyValue(champ, out var ancien) || ancien?.ToJsonString(Json) != texte)
                {
                    _base.Journal.Ajouter(Operation.Nouvelle(_horlogeJournal, type, entite.Id, champ, texte));
                }
            }

            using var commande = _base.Commande("""
                INSERT INTO entites (type, id, donnees, cree_le, maj_le, supprime_le)
                VALUES ($type, $id, $donnees, $maintenant, $maintenant, NULL)
                ON CONFLICT (type, id) DO UPDATE SET donnees = excluded.donnees, maj_le = excluded.maj_le;
                """);
            commande.Parameters.AddWithValue("$type", type);
            commande.Parameters.AddWithValue("$id", entite.Id.ToString());
            commande.Parameters.AddWithValue("$donnees", nouveau.ToJsonString(Json));
            commande.Parameters.AddWithValue("$maintenant", maintenant);
            commande.ExecuteNonQuery();
        });
    }

    public T? Lire<T>(Guid id) where T : class, IEntite =>
        LireBrut(NomType<T>(), id, inclureSupprimes: false) is { } brut ? Deserialiser<T>(brut.Donnees) : null;

    public IReadOnlyList<T> Lister<T>() where T : class, IEntite
    {
        using var commande = _base.Commande("SELECT donnees FROM entites WHERE type = $type AND supprime_le IS NULL;");
        commande.Parameters.AddWithValue("$type", NomType<T>());
        return LireTout<T>(commande);
    }

    public IReadOnlyList<T> ListerParProjet<T>(Guid projetId) where T : class, IEntite
    {
        if (typeof(T).GetProperty("ProjetId", BindingFlags.Public | BindingFlags.Instance) is null)
        {
            throw new InvalidOperationException($"Le type {typeof(T).Name} n'est pas rattaché à un projet.");
        }

        using var commande = _base.Commande("SELECT donnees FROM entites WHERE type = $type AND projet_id = $projet AND supprime_le IS NULL;");
        commande.Parameters.AddWithValue("$type", NomType<T>());
        commande.Parameters.AddWithValue("$projet", projetId.ToString());
        return LireTout<T>(commande);
    }

    public void Supprimer<T>(Guid id) where T : class, IEntite => MarquerSuppression<T>(id, Instant());

    public void Restaurer<T>(Guid id) where T : class, IEntite => MarquerSuppression<T>(id, null);

    /// <summary>Efface définitivement les éléments supprimés depuis plus de 30 jours.</summary>
    public int PurgerCorbeille()
    {
        var limite = (_horloge.Maintenant - DureeCorbeille).ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        using var commande = _base.Commande("DELETE FROM entites WHERE supprime_le IS NOT NULL AND supprime_le < $limite;");
        commande.Parameters.AddWithValue("$limite", limite);
        return commande.ExecuteNonQuery();
    }

    public string Serialiser<T>(T entite) where T : class, IEntite => JsonSerializer.Serialize(entite, Json);

    public T Deserialiser<T>(string json) where T : class, IEntite =>
        JsonSerializer.Deserialize<T>(json, Json)
        ?? throw new InvalidOperationException($"Données illisibles pour {typeof(T).Name}. Restaurer la dernière sauvegarde.");

    public Guid? ElementParEmpreinte(string empreinte) =>
        Guid.TryParse(Valeur("SELECT element_id FROM empreintes WHERE empreinte = $cle;", empreinte), out var id) ? id : null;

    public void IndexerEmpreinte(string empreinte, Guid elementId, Guid importId)
    {
        using var commande = _base.Commande("INSERT OR REPLACE INTO empreintes (empreinte, element_id, import_id) VALUES ($e, $el, $i);");
        commande.Parameters.AddWithValue("$e", empreinte);
        commande.Parameters.AddWithValue("$el", elementId.ToString());
        commande.Parameters.AddWithValue("$i", importId.ToString());
        commande.ExecuteNonQuery();
    }

    public void RetirerEmpreinte(string empreinte)
    {
        using var commande = _base.Commande("DELETE FROM empreintes WHERE empreinte = $e;");
        commande.Parameters.AddWithValue("$e", empreinte);
        commande.ExecuteNonQuery();
    }

    public Guid? FilParMessageId(string messageIdNormalise) =>
        Guid.TryParse(Valeur("SELECT fil_id FROM fils_messages WHERE message_id = $cle;", messageIdNormalise), out var id) ? id : null;

    public Guid? FilParObjet(string cleObjet) =>
        Guid.TryParse(Valeur("SELECT fil_id FROM fils_objets WHERE cle = $cle;", cleObjet), out var id) ? id : null;

    public void IndexerFil(Guid filId, string? messageIdNormalise, string cleObjet)
    {
        if (!string.IsNullOrWhiteSpace(messageIdNormalise))
        {
            using var parId = _base.Commande("INSERT OR IGNORE INTO fils_messages (message_id, fil_id) VALUES ($m, $f);");
            parId.Parameters.AddWithValue("$m", messageIdNormalise);
            parId.Parameters.AddWithValue("$f", filId.ToString());
            parId.ExecuteNonQuery();
        }

        if (!string.IsNullOrWhiteSpace(cleObjet))
        {
            using var parObjet = _base.Commande("INSERT OR IGNORE INTO fils_objets (cle, fil_id) VALUES ($c, $f);");
            parObjet.Parameters.AddWithValue("$c", cleObjet);
            parObjet.Parameters.AddWithValue("$f", filId.ToString());
            parObjet.ExecuteNonQuery();
        }
    }

    public void IndexerTexte(string entite, Guid id, string texte, bool nouveau = false) => _base.Recherche.Indexer(entite, id, texte, nouveau);

    public IReadOnlyList<TrouveRecherche> Rechercher(string saisie, int limite = 30) =>
        _base.Recherche.Chercher(saisie, limite).Select(r => new TrouveRecherche(r.Entite, r.EntiteId, r.Extrait)).ToList();

    /// <summary>Nom stable du type dans la base et le journal (« echange », « tache »…).</summary>
    public static string NomType<T>() => typeof(T).Name.ToLowerInvariant();

    private void MarquerSuppression<T>(Guid id, string? date) where T : class, IEntite
    {
        var type = NomType<T>();
        _base.EnTransaction(() =>
        {
            using var commande = _base.Commande("UPDATE entites SET supprime_le = $date, maj_le = $maj WHERE type = $type AND id = $id;");
            commande.Parameters.AddWithValue("$date", (object?)date ?? DBNull.Value);
            commande.Parameters.AddWithValue("$maj", Instant());
            commande.Parameters.AddWithValue("$type", type);
            commande.Parameters.AddWithValue("$id", id.ToString());
            if (commande.ExecuteNonQuery() == 0)
            {
                throw new InvalidOperationException($"Élément introuvable ({type} {id}). Actualiser la vue, puis réessayer.");
            }

            _base.Journal.Ajouter(Operation.Nouvelle(_horlogeJournal, type, id, "supprime_le", date is null ? null : JsonSerializer.Serialize(date)));
            if (date is not null)
            {
                _base.Recherche.Retirer(type, id);
            }
        });
    }

    private (string Donnees, string? SupprimeLe)? LireBrut(string type, Guid id, bool inclureSupprimes)
    {
        using var commande = _base.Commande("SELECT donnees, supprime_le FROM entites WHERE type = $type AND id = $id;");
        commande.Parameters.AddWithValue("$type", type);
        commande.Parameters.AddWithValue("$id", id.ToString());
        using var lecteur = commande.ExecuteReader();
        if (!lecteur.Read())
        {
            return null;
        }

        var supprime = lecteur.IsDBNull(1) ? null : lecteur.GetString(1);
        return supprime is not null && !inclureSupprimes ? null : (lecteur.GetString(0), supprime);
    }

    private List<T> LireTout<T>(Microsoft.Data.Sqlite.SqliteCommand commande) where T : class, IEntite
    {
        var resultat = new List<T>();
        using var lecteur = commande.ExecuteReader();
        while (lecteur.Read())
        {
            resultat.Add(Deserialiser<T>(lecteur.GetString(0)));
        }

        return resultat;
    }

    private string? Valeur(string sql, string cle)
    {
        using var commande = _base.Commande(sql);
        commande.Parameters.AddWithValue("$cle", cle);
        return commande.ExecuteScalar() as string;
    }

    private string Instant() => _horloge.Maintenant.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
}
