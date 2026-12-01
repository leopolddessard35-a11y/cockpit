using Microsoft.Data.Sqlite;

namespace Cockpit.Infrastructure.Stockage;

/// <summary>
/// Évolutions successives du schéma, numérotées par <c>PRAGMA user_version</c>.
/// Chaque étape s'applique une seule fois, dans une transaction.
/// </summary>
internal static class Migrations
{
    private static readonly string[] Etapes =
    [
        // 1 : journal d'opérations et index plein texte.
        """
        CREATE TABLE operations (
            id         TEXT PRIMARY KEY,
            horloge    TEXT NOT NULL,
            appareil   TEXT NOT NULL,
            entite     TEXT NOT NULL,
            entite_id  TEXT NOT NULL,
            champ      TEXT NOT NULL,
            valeur     TEXT
        ) STRICT;
        CREATE INDEX ix_operations_horloge ON operations (horloge);
        CREATE INDEX ix_operations_entite  ON operations (entite, entite_id);

        CREATE VIRTUAL TABLE recherche USING fts5(
            entite UNINDEXED,
            entite_id UNINDEXED,
            texte,
            tokenize = 'unicode61 remove_diacritics 2'
        );
        """,
    ];

    public static void Appliquer(SqliteConnection connexion)
    {
        var actuelle = Convert.ToInt32(BaseLocale.Scalaire(connexion, "PRAGMA user_version;"), System.Globalization.CultureInfo.InvariantCulture);
        if (actuelle > Etapes.Length)
        {
            throw new BaseIllisibleException(
                $"Cette base a été créée par une version plus récente de Cockpit (schéma {actuelle}). " +
                "Mettre à jour Cockpit pour l'ouvrir ; la base n'a pas été modifiée.");
        }

        for (var version = actuelle + 1; version <= Etapes.Length; version++)
        {
            using var transaction = connexion.BeginTransaction();
            BaseLocale.Executer(connexion, Etapes[version - 1], transaction);
            BaseLocale.Executer(connexion, $"PRAGMA user_version = {version};", transaction);
            transaction.Commit();
        }
    }
}
