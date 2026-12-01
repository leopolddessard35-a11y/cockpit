# Décision 0001 : chiffrement de la base locale avec SQLCipher

- **Date** : 01/12/2026
- **Statut** : retenue pour le développement, **à revoir avant la mise en production** (phase 4)

## Contexte

Le CDC (§8, §11) exige une base SQLite chiffrée en AES-256, avec recherche plein texte FTS5 et mode WAL, sous .NET.

## Ce que le prototype a vérifié (phase 0)

Le prototype utilise `Microsoft.Data.Sqlite.Core` 10.0.15 et `SQLitePCLRaw.bundle_e_sqlcipher` 2.1.11. Tests d'intégration : `tests/Cockpit.Infrastructure.Tests`.

| Vérification | Résultat |
|---|---|
| Module chargé | `PRAGMA cipher_version` = **4.5.2 community** |
| Fichier chiffré sur le disque | En-tête aléatoire, aucun texte en clair retrouvé |
| Mauvaise clé | Refus, avec un message de reprise destiné à l'utilisateur |
| FTS5 | Disponible ; recherche insensible aux accents (`remove_diacritics 2`) |
| WAL, `synchronous = FULL`, clés étrangères | Actifs |
| Clé | 256 bits aléatoires, passée en clé brute (`x'…'`), sans dérivation de mot de passe |

## Risques

1. **Paquet gelé.** `SQLitePCLRaw.bundle_e_sqlcipher` n'évolue plus depuis la 2.1.11 (décembre 2024). La génération 3.x de SQLitePCLRaw, utilisée par Microsoft.Data.Sqlite 11, ne fournit plus SQLCipher. Nous restons donc sur Microsoft.Data.Sqlite **10.x**, qui convient à .NET 10 LTS.
2. **Moteur ancien.** SQLCipher 4.5.2 (2022) embarque une version de SQLite qui ne reçoit plus de correctifs de sécurité.

## Options pour la production

| Option | Avantages | Inconvénients |
|---|---|---|
| A. Garder le paquet communautaire | Gratuit, fonctionne aujourd'hui | Plus de correctifs ; risque de sécurité qui augmente avec le temps |
| B. **SQLCipher Commercial Edition for .NET** (Zetetic) | Maintenu, version récente de SQLite, support | Licence payante |
| C. Compiler soi-même SQLCipher Community à jour et l'empaqueter | Gratuit, à jour | Chaîne de compilation native Windows à maintenir |

**Recommandation** : option B avant la mise en production. Le code n'en dépend pas : seul le paquet natif change, l'API `Microsoft.Data.Sqlite` reste la même. **Décision d'achat à prendre par vous ou votre DSI.**
