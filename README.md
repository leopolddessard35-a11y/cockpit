# Cockpit

Application de bureau Windows pour piloter 8 projets en parallèle depuis un seul écran, **en local d'abord** : base chiffrée sur le poste, aucun appel réseau non prévu, imports manuels (Outlook, captures, CSV).

- Spécifications : [`cahier-des-charges.md`](cahier-des-charges.md)
- Maquettes validées : [`maquettes/`](maquettes/) (jetons de design dans [`maquettes/src/styles/tokens.css`](maquettes/src/styles/tokens.css))
- Cadrage, décisions et plan par phases : [`docs/CADRAGE.md`](docs/CADRAGE.md)

> **État actuel : phase 0 (socle) en cours.** Seul le domaine du calendrier de travail est livré. L'interface, la base chiffrée et l'hôte Windows arrivent dans les étapes suivantes. Voir « Avancement » plus bas.

---

## Architecture cible

```
cockpit/
├── src/
│   ├── Cockpit.Domain/          Règles métier pures (aucune dépendance) ........ livré : calendrier
│   ├── Cockpit.Application/     Services, bus d'événements, ports .............. à venir
│   ├── Cockpit.Infrastructure/  SQLCipher + FTS5, journal d'opérations, imports  à venir
│   └── Cockpit.Windows/         Hôte WPF + WebView2, OCR, DPAPI, notifications .. à venir
├── ui/                          Interface React + TypeScript + Vite + Tailwind .. à venir
├── tests/
│   └── Cockpit.Domain.Tests/    Tests unitaires du domaine (xUnit)
├── maquettes/                   Sources de référence visuelles
└── docs/CADRAGE.md              Décisions et plan
```

**Principes** :
- Le domaine et les services d'application ne connaissent ni l'interface, ni la base, ni Windows : ils se testent sur n'importe quelle machine.
- L'interface React ne fait que de l'affichage. Elle dialogue avec l'hôte .NET par un pont typé et s'abonne aux événements pour se rafraîchir.
- Tout est embarqué dans le paquet, sans CDN. Le seul trafic réseau autorisé est la synchronisation de fichiers (phase 4) et la mise à jour de l'application.

---

## Prérequis

| Outil | Version | Usage |
|---|---|---|
| [SDK .NET](https://dotnet.microsoft.com/download/dotnet/10.0) | 10.0 (LTS) | Domaine, services, tests, hôte Windows |
| Windows 10 22H2 ou Windows 11, 64 bits | — | Exécution de l'application (à partir de l'hôte WPF) |
| Node.js | 22 LTS | Interface React (à partir de l'étape « coque ») |

Vérifier l'installation :

```bash
dotnet --version
```

## Configuration locale

Aucune configuration n'est requise pour le domaine. Pour l'application complète, les emplacements prévus par défaut seront (décision A22, modifiables dans les Réglages) :

- Dossier de dépôt surveillé : `%USERPROFILE%\Cockpit\Dépôt`
- Base chiffrée : `%LOCALAPPDATA%\Cockpit\cockpit.db`
- Sauvegardes chiffrées (30 jours) : `%LOCALAPPDATA%\Cockpit\Sauvegardes`

Les fichiers de base et de sauvegarde sont exclus de Git (`.gitignore`).

## Exécuter les tests

```bash
dotnet test
```

Pour un seul domaine de règles, par exemple le calendrier :

```bash
dotnet test --filter "FullyQualifiedName~Calendrier"
```

## Lancer en développement et compiler

Compiler toute la solution :

```bash
dotnet build
```

Les commandes de lancement de l'interface (`npm run dev`) et de l'application Windows (`dotnet run --project src/Cockpit.Windows`) seront documentées ici dès que ces projets existeront. Le paquet MSIX est prévu en phase 4.

---

## Avancement

### Implémenté
- **Calendrier de travail** (`Cockpit.Domain.Calendrier`, CDC §16) :
  - 11 jours fériés français calculés hors ligne (date de Pâques par l'algorithme de Meeus), avec en option la Pentecôte travaillée et les fériés d'Alsace-Moselle ;
  - congés, RTT et autres absences, avec demi-journées ;
  - ajout et décompte de jours ouvrés, report au premier jour ouvré, échéance ramenée au dernier jour ouvré précédent, explication d'un jour non ouvré (« Jour férié : Noël ») ;
  - deux décomptes (décision A24) : **Utilisateur** (hors congés) et **Ouvré** (les attentes client vieillissent pendant un congé) ;
  - capacité d'une période (« 7,5 jours ouvrés sur 9 ») ;
  - 57 tests unitaires, dont les cas du jeu de démonstration des maquettes.

### Reste à faire en phase 0
- Prototype SQLCipher + FTS5 sous .NET 10 (licence à confirmer), journal d'opérations.
- Bus d'événements et services d'application.
- Coque de l'interface React fidèle aux maquettes.
- Hôte WPF + WebView2, avec Mica sous Windows 11.

### Phases suivantes
Voir [`docs/CADRAGE.md`](docs/CADRAGE.md) §3.
