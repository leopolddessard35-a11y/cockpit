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

        // 2 : entités (JSON), index de déduplication et des fils.
        """
        CREATE TABLE entites (
            type        TEXT NOT NULL,
            id          TEXT NOT NULL,
            donnees     TEXT NOT NULL,
            cree_le     TEXT NOT NULL,
            maj_le      TEXT NOT NULL,
            supprime_le TEXT,
            projet_id   TEXT GENERATED ALWAYS AS (json_extract(donnees, '$.ProjetId')) VIRTUAL,
            PRIMARY KEY (type, id)
        );
        CREATE INDEX ix_entites_projet ON entites (type, projet_id) WHERE supprime_le IS NULL;
        CREATE INDEX ix_entites_suppression ON entites (supprime_le) WHERE supprime_le IS NOT NULL;

        CREATE TABLE empreintes (
            empreinte  TEXT PRIMARY KEY,
            element_id TEXT NOT NULL,
            import_id  TEXT NOT NULL
        ) STRICT;
        CREATE INDEX ix_empreintes_import ON empreintes (import_id);

        CREATE TABLE fils_messages (message_id TEXT PRIMARY KEY, fil_id TEXT NOT NULL) STRICT;
        CREATE TABLE fils_objets (cle TEXT PRIMARY KEY, fil_id TEXT NOT NULL) STRICT;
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
