# Cockpit

Application de bureau Windows pour piloter 8 projets en parallèle depuis un seul écran, **en local d'abord** : base chiffrée sur le poste, aucun appel réseau non prévu, imports manuels (Outlook, captures, CSV).

- Spécifications : [`cahier-des-charges.md`](cahier-des-charges.md)
- Maquettes validées : [`maquettes/`](maquettes/) (jetons de design dans [`maquettes/src/styles/tokens.css`](maquettes/src/styles/tokens.css))
- Cadrage, décisions et plan par phases : [`docs/CADRAGE.md`](docs/CADRAGE.md)

> **État actuel : phase 0 (socle) en cours.** Domaine (calendrier, santé, journal), prototype de base chiffrée et coque de l'interface livrés. L'hôte Windows (fenêtre WPF + WebView2) reste à faire. Voir « Avancement » plus bas.

---

## Architecture cible

```
cockpit/
├── src/
│   ├── Cockpit.Domain/          Règles métier pures (aucune dépendance) ........ calendrier, santé, journal
│   ├── Cockpit.Application/     Services, bus d'événements, ports .............. à venir
│   ├── Cockpit.Infrastructure/  SQLCipher + FTS5, journal d'opérations, imports  prototype de base
│   └── Cockpit.Windows/         Hôte WPF + WebView2, OCR, DPAPI, notifications .. à venir
├── ui/                          Interface React + TypeScript + Vite + Tailwind .. coque et 3 écrans
│   ├── src/styles/tokens.css    Source unique des variables visuelles
│   ├── src/pont/                Contrat interface ↔ hôte .NET, pont WebView2
│   └── src/demo/                Données des maquettes et pont de démonstration
├── tests/
│   ├── Cockpit.Domain.Tests/          Tests unitaires du domaine (xUnit)
│   └── Cockpit.Infrastructure.Tests/  Tests d'intégration de la base chiffrée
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
| Node.js | 22 LTS | Interface React |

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

Tests .NET (domaine et base chiffrée) :

```bash
dotnet test
```

Tests de l'interface (depuis `ui/`, après `npm install`) :

```bash
npm test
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

Interface seule, dans un navigateur, avec les données de démonstration (depuis `ui/`) :

```bash
npm install
```

```bash
npm run dev
```

Compiler l'interface pour l'hôte Windows (sortie dans `ui/dist/`) :

```bash
npm run build
```

Produire l'aperçu en un seul fichier HTML (sortie dans `ui/dist-apercu/cockpit-apercu.html`) :

```bash
npm run build:apercu
```

Le lancement de l'application Windows (`dotnet run --project src/Cockpit.Windows`) sera documenté ici dès que l'hôte existera. Le paquet MSIX est prévu en phase 4.

---

## Avancement

### Implémenté
- **Calendrier de travail** (`Cockpit.Domain.Calendrier`, CDC §16) :
  - 11 jours fériés français calculés hors ligne (date de Pâques par l'algorithme de Meeus), avec en option la Pentecôte travaillée et les fériés d'Alsace-Moselle ;
  - congés, RTT et autres absences, avec demi-journées ;
  - ajout et décompte de jours ouvrés, report au premier jour ouvré, échéance ramenée au dernier jour ouvré précédent, explication d'un jour non ouvré (« Jour férié : Noël ») ;
  - deux décomptes (décision A24) : **Utilisateur** (hors congés) et **Ouvré** (les attentes client vieillissent pendant un congé) ;
  - capacité d'une période (« 7,5 jours ouvrés sur 9 ») ;
- **Santé des projets** (`Cockpit.Domain.Sante`, CDC §4 et décisions A6 à A9, A12) : rouge, orange, vert avec toutes les causes, la plus grave d'abord ; info-bulle explicative ; seuils par projet ; ordre « du plus urgent au plus serein ».
- **Journal d'opérations** (`Cockpit.Domain.Journal`) : horloge logique hybride, strictement croissante même si l'heure de Windows recule.
- **Base locale chiffrée, prototype** (`Cockpit.Infrastructure.Stockage`) : SQLCipher AES-256 vérifié sur le disque, WAL, migrations, recherche plein texte FTS5 insensible aux accents, journal d'opérations idempotent. Voir la décision [0001](docs/decisions/0001-sqlcipher.md) : le paquet communautaire est gelé, une licence commerciale est recommandée avant la production.
- **Interface** (`ui/`) : coque fidèle aux maquettes (barre latérale, palette Ctrl+K, panneau latéral, notifications avec Annuler, thème clair et sombre qui suit Windows, lien d'évitement, squelette de chargement au-delà de 200 ms) ; écrans Aujourd'hui, Tableau de bord et Relances avec les données de démonstration ; contrat du pont et pont WebView2.
- **Tests** : 101 tests .NET et 20 tests d'interface, dont des tests automatiques des règles visuelles (aucune couleur en dur, vert/orange/rouge réservés à la santé).

### Reste à faire en phase 0
- Hôte WPF + WebView2 (fenêtre, Mica sous Windows 11, pont .NET ↔ interface), clé protégée par DPAPI. **À faire et à tester sur un PC Windows.**
- Bus d'événements et services d'application côté .NET.

### Écarts encore ouverts
- M6 : un clic sur le bandeau du tableau de bord ouvre la vue correspondante, comme dans la maquette. Le CDC prévoit plutôt un filtre de la vue ; à trancher.

### Phases suivantes
Voir [`docs/CADRAGE.md`](docs/CADRAGE.md) §3.
