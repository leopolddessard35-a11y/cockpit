# Cockpit

Application de bureau Windows pour piloter 8 projets en parallèle depuis un seul écran, **en local d'abord** : base chiffrée sur le poste, aucun appel réseau non prévu, imports manuels (Outlook, captures, CSV).

- Spécifications : [`cahier-des-charges.md`](cahier-des-charges.md)
- Maquettes validées : [`maquettes/`](maquettes/) (jetons de design dans [`maquettes/src/styles/tokens.css`](maquettes/src/styles/tokens.css))
- Cadrage, décisions et plan par phases : [`docs/CADRAGE.md`](docs/CADRAGE.md)

> **État actuel : phases 0 et 1 terminées** (reste à essayer sur le PC), phase 2 commencée (recette, livraisons). Application Windows installable depuis les Releases GitHub ; voir « Avancement » plus bas.

---

## Architecture cible

```
cockpit/
├── src/
│   ├── Cockpit.Domain/          Règles métier pures : calendrier, santé, journal, analyse des imports, entités
│   ├── Cockpit.Application/     Services (import, boîte d'entrée, tableau de bord, tâches), bus, ports
│   ├── Cockpit.Infrastructure/  Base SQLCipher + FTS5, entrepôt, coffre chiffré, lecteurs de fichiers, sauvegardes
│   ├── Cockpit.Hote/            Clé, composition des services, répartiteur du pont (sans Windows, testé)
│   └── Cockpit.Windows/         Coque WPF + WebView2, DPAPI, OCR Windows
├── ui/                          Interface React + TypeScript + Vite + Tailwind .. coque et 3 écrans
│   ├── src/styles/tokens.css    Source unique des variables visuelles
│   ├── src/pont/                Contrat interface ↔ hôte .NET, pont WebView2
│   └── src/demo/                Données des maquettes et pont de démonstration
├── tests/
│   ├── Cockpit.Domain.Tests/          Tests unitaires du domaine (xUnit)
│   ├── Cockpit.Infrastructure.Tests/  Base chiffrée, coffre, lecteurs de fichiers, sauvegardes
│   ├── Cockpit.Application.Tests/     Import et boîte d'entrée de bout en bout, tableau de bord, contrat d'interface
│   └── Cockpit.Hote.Tests/            Pont complet sur base chiffrée, gestion de la clé
├── maquettes/                   Sources de référence visuelles
└── docs/CADRAGE.md              Décisions et plan
```

**Principes** :
- Le domaine et les services d'application ne connaissent ni l'interface, ni la base, ni Windows : ils se testent sur n'importe quelle machine.
- L'interface React ne fait que de l'affichage. Elle dialogue avec l'hôte .NET par un pont typé et s'abonne aux événements pour se rafraîchir.
- Tout est embarqué dans le paquet, sans CDN. Le seul trafic réseau autorisé est la synchronisation de fichiers (phase 4) et la mise à jour de l'application.

---

## Installer Cockpit sur un PC Windows

Aucun droit d'administrateur n'est nécessaire : Cockpit n'écrit que dans le profil de l'utilisateur.

**Prérequis du PC** : Windows 10 (version 1903 ou plus récente) ou Windows 11, 64 bits, et le composant **Microsoft Edge WebView2 Runtime** (présent par défaut sur Windows 11 et sur la plupart des Windows 10 avec Edge ; sinon, le demander au support informatique).

1. Télécharger **Cockpit-win-x64.zip** depuis la page **Releases** du dépôt, version « Dernière version » : https://github.com/leopolddessard35-a11y/cockpit/releases/tag/derniere (il faut être connecté à GitHub avec un compte ayant accès au dépôt). Chaque version est construite et vérifiée sur un vrai Windows avant d'être publiée.
2. Clic droit sur le zip, **Propriétés**, cocher **Débloquer** si la case existe, puis **Extraire tout** dans un dossier de votre choix, par exemple `C:\Users\<vous>\Cockpit-app`. Ne pas le placer dans un dossier synchronisé (OneDrive) : l'application écrit à côté de lui.
3. Lancer **Cockpit.exe**.

Au premier lancement, Cockpit crée sa clé de chiffrement, protégée par le compte Windows, puis la base. Il n'y a aucune donnée au départ : créer les clients (**Réglages, Clients**), puis les projets.

Où sont les données (aucune ne quitte le poste) :

| Contenu | Emplacement |
|---|---|
| Base chiffrée (SQLCipher, AES-256) | `%LOCALAPPDATA%\Cockpit\cockpit.db` |
| Clé, protégée par le compte Windows (DPAPI) | `%LOCALAPPDATA%\Cockpit\cle.bin` |
| Originaux et pièces jointes, chiffrés | `%LOCALAPPDATA%\Cockpit\coffre` |
| Sauvegardes chiffrées quotidiennes (30 jours) | `%LOCALAPPDATA%\Cockpit\Sauvegardes` |
| Journal des erreurs | `%LOCALAPPDATA%\Cockpit\journal.log` |

**Si Windows ou l'antivirus bloque l'exécutable** (il n'est pas signé numériquement) : demander au support informatique d'autoriser `Cockpit.exe`, ou de le signer. **Ne perdez pas `cle.bin`** : sans elle, la base est illisible. Elle n'est lisible que par votre compte Windows ; pour changer de PC, restaurer une sauvegarde n'est donc possible qu'avec la clé de l'ancien poste (la synchronisation entre postes arrive en phase 4).

### Faire arriver vos mails Outlook

Avec le **nouvel Outlook** (pas de macros), on glisse les mails dans le dossier de dépôt, un sous-dossier par projet :
1. Dans Cockpit : *Réglages, Outlook*, puis *Préparer les dossiers* (un dossier par projet dans `%USERPROFILE%\Cockpit\Dépôt`) et *Ouvrir le dépôt*.
2. Dans Outlook, ouvrir un dossier client (ACF, FHW…), cliquer dans la liste, Ctrl+A.
3. Glisser la sélection sur le dossier du même nom dans l'Explorateur. Les sous-dossiers comptent aussi (`ACF\AMS`, `FHW\JIRA CLIENT`) : Cockpit déduit le projet du dossier, ce qui rend le tri très fiable.
4. Cockpit prend les fichiers en 15 secondes, ou tout de suite avec *Synchroniser maintenant*.

Le nouvel Outlook ne dépose souvent qu'**un seul** mail quand on en glisse plusieurs. Pour un lot (100 à 200 mails) : sélectionner, clic droit, *Transférer en tant que pièce jointe* (à soi-même), ouvrir le message, *Télécharger tout* (un .zip), puis glisser ce **.zip** dans le dossier du projet : Cockpit en sort chaque mail. Pour un mail seul qui ne se dépose pas : l'ouvrir, puis ⋯, *Enregistrer sous*. Avec **Outlook classique**, une macro (Réglages, Outlook, repliée) fait la même chose automatiquement, si votre DSI autorise les macros.
### Logo et icône

Le logo (carré bleu d'action avec un cadran de tableau de bord) est dessiné dans `assets/logo/cockpit.svg`. Il sert d'icône à `Cockpit.exe`, à la fenêtre et à la barre des tâches (`src/Cockpit.Windows/Assets/cockpit.ico`, 7 tailles de 16 à 256 px) et de marque dans la barre latérale (`ui/src/composants/Logo.tsx`). Pour mettre le logo de l'entreprise : remplacer `cockpit.ico` par un fichier `.ico` multi-tailles et le dessin de `Logo.tsx`, puis relancer la construction. Windows garde les icônes en cache : après une mise à jour, l'ancienne icône peut rester affichée sur un raccourci ou dans la barre des tâches ; supprimer puis recréer le raccourci, ou redémarrer l'Explorateur, la renouvelle.

### Mises à jour

Cockpit ne se met pas à jour tout seul et ne fait **aucun appel réseau** pour le savoir (règle du cahier des charges). Pour passer à la dernière version :

1. Fermer Cockpit.
2. Télécharger le nouveau zip depuis la page Releases (le numéro de version figure dans le titre de la fenêtre et de la release).
3. Extraire le zip **par-dessus l'ancien dossier**, en remplaçant les fichiers, puis relancer **Cockpit.exe**.

Vos données ne sont jamais touchées par ce remplacement : elles sont dans `%LOCALAPPDATA%\Cockpit`, pas dans le dossier de l'application. Au premier lancement d'une nouvelle version, Cockpit copie d'abord la base (déjà chiffrée) et la clé dans `%LOCALAPPDATA%\Cockpit\Sauvegardes\avant-mise-a-jour-…`, puis applique les évolutions de schéma si besoin. Une version plus ancienne refuse d'ouvrir une base créée par une version plus récente, avec un message clair, sans la modifier. La mise à jour automatique (paquet MSIX signé) est prévue en phase 4.

Pour produire le paquet soi-même : `pwsh scripts/publier-windows.ps1` (SDK .NET 10 et Node.js 22 requis).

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

Lancer l'application Windows depuis les sources (sur Windows, après `npm run build` dans `ui/`) : `dotnet run --project src/Cockpit.Windows`. Le paquet MSIX est prévu en phase 4.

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
- **Tests à la fin de la phase 0** : 101 tests .NET et 20 tests d'interface, dont des tests automatiques des règles visuelles (aucune couleur en dur, vert/orange/rouge réservés à la santé).

### Phase 1 : implémenté (moteur et interface, hors hôte Windows)
- **Analyse des imports** (`Cockpit.Domain.Import`) : empreinte de dédoublonnage (Message-ID, sinon contenu ou octets), objet nettoyé et regroupement des fils (In-Reply-To, References, objet), dates, montants (euros, jours) et demandes explicites avec butoir, langue, sens envoyé/reçu, proposition de projet expliquée (fil, règles apprises, domaine du client, mots-clés), actions suggérées, réponses automatiques, tableaux de budget et de jalons, fil Teams collé.
- **Lecture locale des fichiers** (`Cockpit.Infrastructure.Lecture`) : .eml (MimeKit), .msg (MsgReader), .ics (Ical.Net), .csv (séparateur et encodage Windows-1252 détectés), .xlsx (ExcelDataReader), captures (OCR par un port que l'hôte Windows implémentera avec `Windows.Media.Ocr`), texte collé.
- **Persistance** : entités en JSON dans la base chiffrée, journal champ par champ, suppression logique récupérable 30 jours ; coffre des originaux et pièces jointes chiffré en AES-256-GCM, une copie par empreinte.
- **Boîte d'entrée** (`ServiceImport`, `ServiceBoiteEntree`) : compte rendu « N nouveaux, M doublons », validation, correction du projet avec règle apprise, attente de réponse (case pré-cochée), clôture d'attente par la réponse du client, annulation du dernier classement et d'un import en bloc pendant 30 jours.
- **Tableau de bord** (`ServiceTableauDeBord`) : instantané calculé depuis la base ; 8 projets et 5 000 éléments en moins d'une seconde (test de performance).
- **Sauvegardes** (`ServiceSauvegarde`) : quotidiennes, chiffrées, conservées 30 jours ; restauration vérifiée, base actuelle mise de côté.
- **Interface** : écran Boîte d'entrée fidèle à la maquette (Entrée, Tab, Retour arrière, Ctrl+Z), glisser-déposer sur toute la fenêtre, collage Ctrl+V d'une capture ou d'un texte.
- **Design en verre façon macOS 27** (décision A36) : tuiles translucides, barre latérale flottante, onglets segmentés, thèmes clair et sombre, replis opaques (réglage « moins de transparence », contraste élevé), contraste AA vérifié par test. Vocabulaire de l'utilisateur : MEP, PV, devis, avenant ; exports Jira reconnus (A34).
- **Modules et mode** (décision A32) : un projet par client, découpé en modules (AMS et PIFI pour ACF), mode Run ou Build ; filtre par module dans la fiche ; données de démonstration sur les 8 clients AidPortfolio (A33, A40).
- **Projets en run** (décisions A28 à A31) : tâches en retard prises en compte dans la santé (orange, rouge si prioritaire, réglable par projet) ; export de tickets (GLPI, Jira, ServiceNow…) importé en tâches, mises à jour au réimport.
- **Tests** : 542 tests .NET (308 domaine, 53 infrastructure, 136 application, 45 hôte) et 126 tests d'interface ; un test de contrat garantit que les champs C# et TypeScript restent identiques ; les tests passent sous plusieurs fuseaux horaires.

- **Écrans de saisie** : fiche projet (vue d'ensemble, planning des jalons et livraisons, to-dos avec saisie rapide, budget par lot d'évolutions et avenants, échanges), création et modification de projet (méthode, statut, seuils de santé, mots-clés d'import, lien Claude), réglages (profil et adresses, calendrier et congés avec demi-journées, clients, projets terminés ou archivés, règles de classement, journal des imports annulables), recherche plein texte dans la palette Ctrl+K. Une échéance posée un jour non ouvré est signalée avec le jour ouvré précédent à proposer (CDC §16). Les erreurs s'affichent sous le champ concerné ; les suppressions sont annulables.

- **Rangement automatique par l'objet** (A52) : un mail dont l'objet contient le nom du projet entre crochets (« [ACF] … ») est reconnu à coup sûr (nom du projet, de son client, d'un module, ou mot-clé d'import) et peut être rangé d'un coup, sans tâche ni attente, annulable en bloc. À l'import d'une archive : cases « Ranger tout de suite… » et « Ne pas importer les mails sans projet entre crochets ».

- **Initialisation des devis et des PV** (A53) : Livraisons > « Initialiser les devis et PV » lit le fichier de suivi partagé (.xlsx), reprend à partir d'une date (août 2024 par défaut) les devis et PV de vos clients, crée les projets manquants, relie les PV à leur devis et annule tout d'un geste.

- **Pré-filtrage automatique des mails** (A54) : réglage « Rangement automatique à l'import » (sûrs et probables par défaut) ; réponses automatiques ignorées ; taux de corrections affiché.

- **Tri intelligent des mails** (A57) : domaines des clients lus dans le fichier de suivi et appris, nom du client dans l'objet, tickets Jira rattachés par préfixe, nature des mails (demande, question, réponse…), mois en cours et mois dernier actifs, archives rangées sans action.

- **Mails depuis Outlook** (A58, A59) : on glisse les mails d'un dossier Outlook dans le sous-dossier du dépôt qui porte le nom du projet (nouvel Outlook) ; une macro automatique existe pour Outlook classique. Le dossier d'origine est le signal de tri le plus fiable. « Synchroniser maintenant » force la prise, le reclassement et le rangement. L'import manuel de .pst n'est plus proposé.

### Phase 1 : terminée (reste à essayer sur le PC)
Tout ce que le cahier des charges demande pour la phase 1 est codé et testé, y compris les ajouts de l'utilisateur (rangement automatique, devis et PV).
- **Restauration guidée** (Réglages > Sauvegardes) : choisir une sauvegarde, confirmer ; la restauration se fait à la prochaine ouverture et l'ancienne base est conservée à côté.
- **Dossier de dépôt surveillé** : `%USERPROFILE%\Cockpit\Dépôt` ; un passage toutes les 15 secondes, fichiers rangés dans « Importés » ou « Illisibles ».
- **Saisie rapide Ctrl+Alt+N**, même depuis une autre application (si le raccourci n'est pas déjà pris, sinon dans la fenêtre seulement).
- **Verrouillage après 15 minutes d'inactivité** : l'écran se couvre ; il ne remplace pas la session Windows.
- **Export CSV des enveloppes** enregistré dans `Documents\Cockpit`.
- **Temps d'import** affiché dans chaque compte rendu.
- **Décisions** : pas d'effet Mica (style plat choisi, A47) ; pas d'écran de contacts (poids et délai de relance sont portés par le client ; les contacts servent aux relances, phase 3).
- **À essayer à la main sur le PC** (seul le démarrage est vérifié automatiquement sur Windows) : OCR des captures, glisser-déposer, Ctrl+V, dossier de dépôt, raccourci global, restauration, lecture du .pst réel, initialisation avec le fichier de suivi, usage prolongé. Exécutable non signé (antivirus possible ; signature en phase 4). Relances : phase 3.

### Écarts encore ouverts
- M6 : un clic sur le bandeau du tableau de bord ouvre la vue correspondante, comme dans la maquette. Le CDC prévoit plutôt un filtre de la vue ; à trancher.

### Phases suivantes
Voir [`docs/CADRAGE.md`](docs/CADRAGE.md) §3.
