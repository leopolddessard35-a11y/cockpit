using Microsoft.Data.Sqlite;

namespace Cockpit.Infrastructure.Stockage;

/// <summary>Résultat de recherche plein texte, avec un extrait mis en évidence.</summary>
public sealed record ResultatRecherche(string Entite, Guid EntiteId, string Extrait);

/// <summary>
/// Recherche plein texte locale (FTS5) sur les mails, captures, notes et synthèses Claude (CDC §3, §13).
/// Insensible aux accents et à la casse ; chaque mot saisi est cherché comme début de mot.
/// </summary>
public sealed class IndexRecherche
{
    private readonly SqliteConnection _connexion;

    internal IndexRecherche(SqliteConnection connexion) => _connexion = connexion;

    /// <summary>Indexe (ou réindexe) le texte d'une entité.</summary>
    public void Indexer(string entite, Guid entiteId, string texte)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entite);
        using var transaction = _connexion.BeginTransaction();
        using (var suppression = _connexion.CreateCommand())
        {
            suppression.Transaction = transaction;
            suppression.CommandText = "DELETE FROM recherche WHERE entite = $entite AND entite_id = $id;";
            suppression.Parameters.AddWithValue("$entite", entite);
            suppression.Parameters.AddWithValue("$id", entiteId.ToString());
            suppression.ExecuteNonQuery();
        }

        using (var insertion = _connexion.CreateCommand())
        {
            insertion.Transaction = transaction;
            insertion.CommandText = "INSERT INTO recherche (entite, entite_id, texte) VALUES ($entite, $id, $texte);";
            insertion.Parameters.AddWithValue("$entite", entite);
            insertion.Parameters.AddWithValue("$id", entiteId.ToString());
            insertion.Parameters.AddWithValue("$texte", texte ?? "");
            insertion.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    /// <summary>Cherche les entités contenant tous les mots saisis, les plus pertinentes d'abord.</summary>
    public IReadOnlyList<ResultatRecherche> Chercher(string saisie, int limite = 50)
    {
        var requete = ConstruireRequete(saisie);
        if (requete is null)
        {
            return [];
        }

        using var commande = _connexion.CreateCommand();
        commande.CommandText = """
            SELECT entite, entite_id, snippet(recherche, 2, '[', ']', '…', 12)
            FROM recherche
            WHERE recherche MATCH $requete
            ORDER BY rank
            LIMIT $limite;
            """;
        commande.Parameters.AddWithValue("$requete", requete);
        commande.Parameters.AddWithValue("$limite", limite);

        var resultats = new List<ResultatRecherche>();
        using var lecteur = commande.ExecuteReader();
        while (lecteur.Read())
        {
            resultats.Add(new ResultatRecherche(lecteur.GetString(0), Guid.Parse(lecteur.GetString(1)), lecteur.GetString(2)));
        }

        return resultats;
    }

    /// <summary>
    /// Transforme la saisie libre en requête FTS5 sûre : chaque mot devient une chaîne entre guillemets
    /// suivie de <c>*</c> (préfixe). Les opérateurs FTS5 saisis par erreur ne provoquent donc pas d'erreur.
    /// </summary>
    internal static string? ConstruireRequete(string? saisie)
    {
        if (string.IsNullOrWhiteSpace(saisie))
        {
            return null;
        }

        var mots = saisie
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(m => m.Replace("\"", "", StringComparison.Ordinal))
            .Where(m => m.Any(char.IsLetterOrDigit))
            .Select(m => $"\"{m}\"*")
            .ToList();

        return mots.Count == 0 ? null : string.Join(' ', mots);
    }
}
