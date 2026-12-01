using Cockpit.Domain.Journal;
using Microsoft.Data.Sqlite;

namespace Cockpit.Infrastructure.Stockage;

/// <summary>
/// Journal d'opérations persistant (CDC §8, §9). Écriture idempotente : une opération déjà présente
/// (même identifiant) est ignorée, ce qui permettra de rejouer des segments reçus d'un autre poste.
/// </summary>
public sealed class JournalOperations
{
    private readonly SqliteConnection _connexion;

    internal JournalOperations(SqliteConnection connexion) => _connexion = connexion;

    /// <returns><c>true</c> si l'opération a été ajoutée, <c>false</c> si elle était déjà connue.</returns>
    public bool Ajouter(Operation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        using var commande = _connexion.CreateCommand();
        commande.CommandText = """
            INSERT OR IGNORE INTO operations (id, horloge, appareil, entite, entite_id, champ, valeur)
            VALUES ($id, $horloge, $appareil, $entite, $entiteId, $champ, $valeur);
            """;
        commande.Parameters.AddWithValue("$id", operation.Id.ToString());
        commande.Parameters.AddWithValue("$horloge", operation.Horloge.ToString());
        commande.Parameters.AddWithValue("$appareil", operation.Horloge.Appareil);
        commande.Parameters.AddWithValue("$entite", operation.Entite);
        commande.Parameters.AddWithValue("$entiteId", operation.EntiteId.ToString());
        commande.Parameters.AddWithValue("$champ", operation.Champ);
        commande.Parameters.AddWithValue("$valeur", (object?)operation.Valeur ?? DBNull.Value);
        return commande.ExecuteNonQuery() == 1;
    }

    /// <summary>Opérations dans l'ordre de l'horloge, éventuellement après un horodatage donné.</summary>
    public IReadOnlyList<Operation> Lister(Horodatage? apres = null)
    {
        using var commande = _connexion.CreateCommand();
        commande.CommandText = apres is null
            ? "SELECT id, horloge, entite, entite_id, champ, valeur FROM operations ORDER BY horloge;"
            : "SELECT id, horloge, entite, entite_id, champ, valeur FROM operations WHERE horloge > $apres ORDER BY horloge;";
        if (apres is { } borne)
        {
            commande.Parameters.AddWithValue("$apres", borne.ToString());
        }

        var operations = new List<Operation>();
        using var lecteur = commande.ExecuteReader();
        while (lecteur.Read())
        {
            operations.Add(new Operation(
                Guid.Parse(lecteur.GetString(0)),
                Horodatage.Lire(lecteur.GetString(1)),
                lecteur.GetString(2),
                Guid.Parse(lecteur.GetString(3)),
                lecteur.GetString(4),
                lecteur.IsDBNull(5) ? null : lecteur.GetString(5)));
        }

        return operations;
    }
}
