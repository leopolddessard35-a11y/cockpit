# Cockpit : étape 1, cadrage et plan d'exécution

> Document de travail produit avant tout code applicatif. Sources : `cahier-des-charges.md` (CDC, version du 01/12/2026) et `maquettes/` (maquettes v1).
> **Statut : en attente de validation.** Aucun fichier applicatif ne sera créé avant votre accord.

---

## 1. Compréhension du produit et de l'architecture cible

1. Cockpit est une application de bureau Windows 10/11 mono-utilisateur, entièrement hors ligne. Elle permet à un chef de projet de piloter 8 projets depuis un seul écran.
2. Elle répond à une question : « que dois-je traiter maintenant ? ». Écrans : Aujourd'hui, Tableau de bord, Projets, Boîte d'entrée, Réunion, Relances.
3. Les données entrent uniquement par des imports manuels (.msg, .eml, .pst, .ics, .csv, .xlsx, captures, texte collé, bloc COCKPIT, export Claude). Tout passe par une boîte d'entrée où l'application propose et où l'utilisateur valide d'un geste.
4. Règles centrales : santé vert/orange/rouge expliquée au survol, budget avec projection, recette qui verrouille les livraisons, relances classées par un score visible, brouillons jamais envoyés automatiquement.
5. Tous les délais se comptent en jours ouvrés : week-ends, 11 fériés français calculés hors ligne, congés y compris par demi-journée.
6. Hôte .NET (WPF ou WinUI 3) avec une interface React/Tailwind affichée dans WebView2. Le domaine et les services d'application sont isolés et testables sans l'interface.
7. Stockage : un seul fichier SQLite chiffré (SQLCipher AES-256) avec FTS5, en mode WAL. Clé protégée par DPAPI ou Windows Hello. Pièces jointes stockées par empreinte. Originaux jamais modifiés.
8. Chaque modification est écrite dans un journal d'opérations horodaté (UUID, horloge, appareil). Il sert à l'audit, à l'annulation et, en phase 4, à la synchronisation via un dossier OneDrive ou SharePoint.
9. Un bus d'événements interne propage chaque action (import, test KO, échéance décalée) vers les vues abonnées, sans rechargement.
10. Traitements locaux uniquement : OCR `Windows.Media.Ocr`, MimeKit, lecteurs .msg et .pst. Aucun appel réseau, sauf la synchronisation de fichiers et la mise à jour de l'application.
11. Tâches de fond internes : dossier du lundi (vendredi 16 h, lundi 7 h 30), récapitulatif de 9 h, rappel d'import de 9 h (A43), sauvegarde chiffrée quotidienne conservée 30 jours.
12. Distribution en paquet MSIX avec mise à jour automatique, sous réserve de validation par la DSI.

---

## 2. Divergences, ambiguïtés et manques

### 2.1 Écarts entre le CDC et les maquettes

| # | Sujet | CDC | Maquettes | Proposition |
|---|---|---|---|---|
| M1 | **Fichier `tokens.css`** | Un seul fichier de variables CSS (§10) | N'existe pas : variables en ligne dans `.cockpit{…}`, marquées « équivalent provisoire » | Extrait tel quel dans `maquettes/src/styles/tokens.css`, sans changer aucune valeur |
| M2 | **Tailwind** | Interface en React et Tailwind (§8) | CSS sur mesure (classes `.card`, `.btn`…), sans Tailwind | Tailwind branché sur `tokens.css`, classes des maquettes reprises en composants (`@layer components`) pour garder un rendu identique |
| M3 | **Réseau** | Aucun appel réseau (§11) | React chargé depuis `cdn.jsdelivr.net` | Tout embarquer dans le paquet ; politique de sécurité du contenu (CSP) stricte dans WebView2 |
| M4 | **Vue Aujourd'hui enrichie** | Actions du jour, échéances proches, relances (§2, §5) | Ajoute un anneau « santé des 8 projets », un histogramme « charge des 6 prochains jours ouvrés » et des tuiles de filtre par projet | **À trancher** : la consigne interdit d'inventer, mais ces maquettes sont validées. Je propose de les garder, puisqu'elles ne réutilisent que des données du CDC |
| M5 | **Thème** | Clair et sombre, suivant le réglage de Windows | Bouton manuel clair/sombre | Suivre Windows par défaut, garder le bouton comme forçage (**à valider**) |
| M6 | **Bandeau du tableau de bord** | « Clic = filtre la vue » | Le clic navigue vers Aujourd'hui ou Relances | Suivre le CDC (filtrer), ou confirmer la maquette |
| M7 | **Vues absentes des maquettes** | Livraisons (calendrier et taux de préparation), Réglages, Fiche client (poids, délai), Règles de classement, Journal des imports et annulation en bloc, Congés, Bilan « avant départ », « Depuis mon départ », Journal des conflits, Restauration, Verrouillage, Saisie rapide Ctrl+Alt+N, Phases et sprints | Non maquettées (la saisie rapide est simulée par un simple message) | Les concevoir dans le même langage visuel (panneau latéral, cartes, tableaux) et vous les soumettre écran par écran |
| M8 | **Import CSV de « tickets »** | CSV et xlsx = lignes budgétaires, jalons, montants (§3) | « Importer 42 tickets dans le projet » | Écarter : l'entité « ticket » n'existe pas dans le modèle de données (§9) |
| M9 | **Formats déposables** | .msg, .eml, .pst, .ics, .csv, .xlsx, images, archive d'export Claude (.zip), bloc COCKPIT collé, texte Teams collé | La zone de dépôt ne mentionne ni .pst ni .zip | Compléter le texte de la zone de dépôt |
| M10 | **Typographie** | 4 tailles, 2 graisses | 4 tailles (24, 16, 14, 12), plus des exceptions à 13 px (frise, compte rendu) et 20 px (titre réunion) | Ramener ces exceptions aux 4 tailles |
| M11 | **Matériau Mica** | Mica pour la barre latérale | Fond uni `--side` | Mica côté hôte sous Windows 11, fond uni sous Windows 10 ; dans les deux cas, `--side` reste la couleur de repli |
| M12 | **Contraste des éléments non textuels** (WCAG 1.4.11, 3:1 exigé) | AA | Mesures : barres de l'histogramme (`--accent-fill` sur `--surface-2`) = 1,44:1 ; bordures de champs (`--line` sur blanc) = 1,24:1. Tous les textes sont conformes (≥ 4,7:1) | Ajouter une bordure de champ plus contrastée et un contour aux barres, sans toucher la palette (**à valider**) |
| M13 | **Signature et responsable** | Champs remplis automatiquement | « Léopold » codé en dur dans les brouillons et le compte rendu | Nom tiré du profil utilisateur (Réglages) |
| M14 | **Dossier du lundi** | Contient un bloc « Travail fait avec Claude cette semaine » | Bloc absent | L'ajouter avec l'intégration Claude |
| M15 | **Création d'une règle de classement** | Chaque correction de projet crée une règle | La règle est créée dès le changement de liste déroulante | La créer à la validation (Entrée), pour éviter les règles parasites |
| M16 | **Report d'une relance** | « Reporter de 1, 3 ou 7 jours » | Jours ouvrés (`addBiz`) | Jours ouvrés, cohérent avec §16 (**à confirmer**) |

### 2.2 Ambiguïtés et manques du CDC

| # | Point | Pourquoi c'est bloquant ou risqué | Proposition par défaut |
|---|---|---|---|
| A1 | **Schémas « architecture » et « roadmap » non exportés** (`[embedded content]`) | Contenu exact et critères de sortie des 4 phases inconnus | Reconstitués à partir des §12, §13 et §17 (voir §3 ci-dessous) |
| A2 | **Ordre des phases** : le CDC prévoit Claude et le dossier du lundi en phase 2 (§13). Votre consigne les place en phase 3 (lundi) et en phase 4 (Claude) | Conflit direct | **À trancher.** Plan ci-dessous selon votre consigne, avec la variante CDC indiquée |
| A3 | **.NET 8** recommandé (§8) | Support de .NET 8 terminé le **10/11/2026** | **.NET 10 LTS** (supporté jusqu'à novembre 2028) |
| A4 | **Hôte WPF ou WinUI 3** | Choix laissé ouvert | **WPF + WebView2** : plus simple, compatible Windows 10 22H2, MSIX possible. Mica obtenu via l'API DWM sous Windows 11 |
| A5 | **Où vit la logique métier : C# ou TypeScript ?** Le §2 veut une logique réutilisable pour le web, le §14 prévoit un repli « version navigateur autonome » | Une logique en C# n'est pas réutilisable telle quelle dans un navigateur | Domaine en C# : la base, les imports et l'OCR y sont déjà. L'interface React ne fait que l'affichage, via un pont JSON-RPC typé. Le repli navigateur, s'il devient nécessaire, demandera une version TypeScript du domaine (hors v1) |
| A6 | **« Échéance dépassée » (santé rouge)** : quelles échéances ? | Toute tâche en retard rendrait presque tous les projets rouges | Rouge si un **jalon ou une livraison** est dépassé. Une tâche en retard compte comme « blocage » dans le dossier du lundi |
| A7 | **« Relance client en retard » (santé orange)** | Délai dépassé, ou relance proposée mais non faite ? | Une attente validée dont l'ancienneté dépasse le délai du client (en jours ouvrés), sans relance faite ni report en cours |
| A8 | **Budget « prévu »** | Avenants inclus ou non ? | Prévu = budget initial + avenants **signés**, comme le suggère la maquette (« DC-07 non signée ») |
| A9 | **Plusieurs causes de santé** | La maquette n'affiche qu'une raison | Afficher toutes les causes, la plus grave en premier |
| A10 | **Formule du score de relance** | Le CDC ne donne que les poids 40/25/20/15 | Échéance : 40 × (1 − j/10), où j = jours ouvrés restants (0 au-delà de 10 jours, 40 si dépassée). Ancienneté : 25 × min(1, n / (2 × délai client)), soit 25 points atteints à 6 jours pour un délai de 3. Santé : rouge 20, orange 10, vert 0. Client : niveau 1 à 5 × 3. Les maquettes confirment santé et client ; l'ancienneté y est proche (21, 17, 13 pour 5, 4, 3 jours) ; l'échéance y est illustrative. **À valider** |
| A11 | **« Limite de relances »** | Au-delà du 3ᵉ niveau (escalade), rien n'est défini | File limitée à 5 cartes par jour (réglable). Après une escalade sans réponse, la carte reste au niveau « escalade » et ne monte plus |
| A12 | **Cycle de vie des livraisons** | Seul « prête » est nommé | Statuts : En préparation → Prête (ou Prête, forcée, avec motif consigné) → Livrée ; Reportée possible. Le forçage n'efface pas le KO : la santé reste rouge tant qu'un test est KO (**à valider**) |
| A13 | **Cycle de vie des tests** | Flux de Revalidation peu détaillé | À préparer → Prêt → En cours → OK ou KO. KO crée une tâche de correction liée. Tâche terminée → test en Revalidation → En cours → OK ou KO. « Non joué » = tout statut autre que OK ou KO |
| A14 | **Registre des décisions, risques et questions** (§6, §13) | Absent du modèle de données (§9) | Ajouter les entités Décision, Risque et Question ouverte, rattachées à un projet et à leur source |
| A15 | **Demi-journées de congé** | Effet sur le décompte des délais non défini | Une demi-journée compte 0,5 pour la capacité (sprints). Pour les délais de relance, le jour reste ouvré |
| A16 | **Saisie au premier lancement** (§7 : adresses d'expéditeur) contre « aucune configuration obligatoire » (§2) | Contradiction | Saisie proposée mais facultative ; adresses déduites des premiers mails envoyés importés, à confirmer |
| A17 | **Collègues internes** | « Une réponse interne ne clôt pas l'attente » suppose de connaître le domaine interne | Domaine interne déduit des adresses de l'utilisateur, modifiable dans les Réglages |
| A18 | **Exécution en arrière-plan** | Ctrl+Alt+N global, notifications et dossier du lundi supposent une application en cours d'exécution | Icône dans la zone de notification et lancement à l'ouverture de session (désactivable) |
| A19 | **Verrouillage après inactivité** | Délai et mode de déverrouillage non précisés | 15 minutes, déverrouillage par Windows Hello, ou par le mot de passe de session si Hello est absent |
| A20 | **« Ouvrir dans Outlook »** | `mailto:` est limité en longueur et ignore le format | Fichier .eml avec `X-Unsent: 1` (ouvert en brouillon par Outlook classique), `mailto:` en repli. Comportement du nouvel Outlook à tester |
| A21 | **Alerte « cas critique »** | Non défini | Un projet qui passe au rouge, ou une échéance dépendante d'une réponse client dans moins d'un jour ouvré |
| A22 | **Emplacements par défaut** | Dossier de dépôt et sauvegardes non précisés | `%USERPROFILE%\Cockpit\Dépôt` et `%LOCALAPPDATA%\Cockpit\Sauvegardes` (modifiables) |
| A23 | **Méthode du projet en phase 1** | « Champ méthode, approche libre et jalons » | Le champ existe dès la phase 1 avec la seule valeur « Libre » ; V et sprints en phase 2 |

### 2.3 Risques techniques à lever tôt

- **SQLCipher sous .NET** : le paquet communautaire (`SQLitePCLRaw.bundle_e_sqlcipher`) n'est pas officiellement maintenu. L'édition de Zetetic est commerciale. → Prototype à faire en phase 0, avec vérification de FTS5 et de la licence.
- **Lecture des .pst** : aucune bibliothèque .NET libre de référence (pistes : XstReader sous licence Ms-PL, ou Aspose, payant). → Je propose de reporter .pst après le MVP. Le CDC n'impose dès la phase 1 que .msg, .eml et le collage.
- **OCR** : `Windows.Media.Ocr` exige le pack de langue français installé sur le poste. → Le détecter et proposer l'installation, avec un message clair.
- **Cet environnement de travail** : je travaille dans un conteneur Linux dans le cloud. Je peux y écrire et tester le domaine, les services, la base et l'interface React (.NET multiplateforme, Node). Je peux compiler l'hôte WPF, mais **pas l'exécuter** ici : WebView2, OCR, DPAPI, notifications et MSIX se valident sur votre PC Windows (session Claude Desktop ou `claude remote-control`). Le SDK .NET n'est pas encore installé dans le conteneur.

---

## 3. Plan de réalisation incrémental

Chaque phase se termine par un critère d'usage réel (§12). Tests automatisés à chaque phase sur les règles critiques.

### Phase 0 : socle technique (prérequis du MVP)
- Solution `.NET 10` : `Cockpit.Domain` (pur, sans dépendance), `Cockpit.Application` (services, bus d'événements, ports), `Cockpit.Infrastructure` (SQLCipher, FTS5, WAL, journal d'opérations, stockage par empreinte), `Cockpit.Windows` (WPF, WebView2, pont JSON-RPC), `ui/` (React, TypeScript, Vite, Tailwind sur `tokens.css`).
- Domaine : **calendrier ouvré** (fériés français calculés par la date de Pâques, Pentecôte travaillée en option, Alsace-Moselle en option, congés et demi-journées).
- Coque de l'interface fidèle aux maquettes : barre latérale, palette Ctrl+K, panneau latéral, notification avec Annuler, états vides et d'erreur, navigation au clavier.
- Clé de base protégée par DPAPI, journal local des erreurs (sans contenu de mails).
- **Tests** : jours ouvrés (fériés 2026 à 2030, Pâques, ponts, congés, demi-journées), journal d'opérations, chiffrement effectif du fichier.
- *Sortie* : l'application démarre en moins de 3 s sur une base chiffrée vide.

### Phase 1 : MVP (socle local, imports manuels, tableau de bord et budgets)
- Projets, clients, contacts (poids, délai de relance), jalons, lignes budgétaires et avenants ; méthode « Libre ».
- Boîte d'entrée : .eml (MimeKit), .msg, .ics, .csv, .xlsx (budgets, jalons), images et Ctrl+V avec OCR local, texte collé (Teams).
- **Déduplication** (Message-ID, sinon empreinte), regroupement des fils (In-Reply-To/References, sinon objet nettoyé de RE:/TR:), proposition de projet, règles de classement visibles et modifiables, annulation d'un import en bloc pendant 30 jours, dossier de dépôt surveillé, compte rendu « 12 nouveaux, 3 doublons ».
- Tableau de bord : bandeau, grille des 8 projets triée par urgence, **santé expliquée**, frise sur 6 semaines, panneau budgets (tri par écart, export CSV), chiffres datés.
- Vue Aujourd'hui (tâches) et saisie rapide Ctrl+Alt+N ; recherche plein texte ; mise à jour en temps réel par le bus.
- Sauvegarde quotidienne chiffrée (30 jours) avec restauration guidée ; verrouillage après inactivité.
- **Tests** : santé (chaque seuil, seuils par projet, causes multiples), déduplication, regroupement des fils, règles de classement, annulation d'import, performance (tableau de bord < 1 s avec 5 000 éléments).
- *Sortie* : l'utilisateur ne reconstitue plus sa vue d'ensemble à la main ; import d'un mail < 2 s.

### Phase 2 : recette, livraisons, dossier du lundi et intégration Claude (ordre du CDC)
- Tâches, tests, livraisons et exigences ; **cycle de vie des tests** (KO crée une tâche de correction, puis Revalidation) ; **verrouillage de livraison** (forçage avec motif consigné) ; jauge de préparation.
- Vues Recette (filtres, preuves) et Livraisons (calendrier, taux) ; création d'un test KO depuis une capture ; brouillon de message client à la date de livraison.
- Préréglages Cycle en V (phases, niveaux de recette, critères de sortie) et Agile (sprints en jours ouvrés, report des éléments non terminés), pour les projets en build.
- **Préréglage Kanban, avancé de la phase 3 (A30)** pour les projets en run : backlog, colonnes réglables, limite d'éléments en cours, tickets importés rangés dans les colonnes ; chaque lot d'évolutions relié à sa livraison et à sa recette (A31).
- Dossier du lundi (vendredi 16 h, lundi 7 h 30, ou premier jour ouvré suivant), mode réunion (chronomètre, notes, décisions, Ctrl+Entrée), compte rendu en texte brut, PDF et Word ; registre des décisions, risques et questions.
- Intégration Claude : bloc `[COCKPIT]` (détection dans le presse-papiers ou collage), archive d'export (.zip), onglet Claude, étiquette « source : Claude », fraîcheur, bloc « Travail fait avec Claude cette semaine » dans le dossier du lundi.
- **Tests** : toutes les transitions d'état des tests et livraisons, transitions interdites, santé « livraison bloquée », capacité d'un sprint, analyse du bloc COCKPIT, déduplication des conversations, génération du dossier.
- *Sortie* : une vraie recette suivie de bout en bout ; réunion du lundi préparée en moins de 15 minutes.

### Phase 3 : relances proactives
- Mails envoyés importés, attentes de réponse (case pré-cochée si une demande est détectée), clôture par réponse du client (hors réponses internes et automatiques), fraîcheur « à vérifier ».
- **Score de relance** visible, file de 5 cartes au maximum, 3 niveaux d'insistance, brouillons en français, report de 1, 3 ou 7 jours ouvrés, « Marquer comme reçu », ouverture dans Outlook.
- Notifications Windows (récapitulatif de 9 h, rappel d'import de 9 h (A43), alerte critique) reportées au premier jour ouvré.
- Bilan « avant départ » et vue « Depuis mon départ » ; préréglages personnalisés ; import .pst par lot en tâche de fond.
- **Tests** : déclenchement, score, niveaux, limite de 5 cartes, report, clôture, pas de relance un jour non ouvré.
- *Sortie* : aucune relance client oubliée.

### Phase 4 : synchronisation entre appareils et distribution
- Segments chiffrés du journal d'opérations via un dossier approuvé par la DSI, règle « dernière modification gagne » par champ, fusion des notes, journal des conflits.
- Paquet MSIX et mise à jour automatique.
- *Sortie* : deux postes cohérents.

---

## 4. Décisions validées (01/12/2026)

| # | Décision |
|---|---|
| 1 | Ordre des phases **du cahier des charges** : Claude et dossier du lundi en phase 2, relances en phase 3 |
| 2 | Pile technique laissée à l'architecte : **.NET 10 LTS, WPF + WebView2, React + TypeScript + Vite + Tailwind, domaine en C#** |
| 3 | **Garder** les ajouts des maquettes : anneau de santé, histogramme de charge, tuiles de projet, bouton de thème (le thème suit Windows par défaut) |
| 4 | Règles métier A6 à A13 **validées** telles que proposées |
| 5 | Budgets **en jours** |
| 6 | Import .pst reporté en phase 3 ; SQLCipher prototypé en phase 0 |
| 7 | Environnement de travail : en discussion |

### Précision apportée pendant l'implémentation

- **A24. Deux façons de compter les jours ouvrés.** Le §16 exclut les congés des délais, mais précise aussi que « les attentes clients continuent de vieillir pendant le congé ». Le calendrier offre donc deux décomptes. Le décompte **Utilisateur** exclut week-ends, fériés et congés : capacité, échéances « sous 5 jours ouvrés », jour où une relance ou une notification est proposée. Le décompte **Ouvré** exclut seulement week-ends et fériés : ancienneté d'une attente client.
- **A25. Données de démonstration de la boîte d'entrée.** Deux éléments de la maquette relèvent d'autres phases : l'import de « tickets » (écarté, M8) et la capture « preuve du test T-14 » (phase 2). Dans l'aperçu, ils sont remplacés par un CSV de budget sans projet reconnu et par une capture rattachée au projet, ce que produit réellement le moteur en phase 1.
- **A26. Règle de classement créée à la validation** (M15 appliqué). Changer le projet dans la liste annonce seulement qu'une règle sera créée ; elle l'est quand l'utilisateur valide, et disparaît si le classement est annulé.
- **A27. Fuseau horaire.** Toutes les dates (import, envoi, réunion) sont ramenées au fuseau de l'utilisateur fourni par l'horloge de l'application, jamais à celui de la machine qui exécute le code.

### Projets en run et en build (décisions du 01/12/2026)

La plupart des projets sont **en run** (support et évolutions, sans planning fourni : c'est le chef de projet qui le construit), quelques-uns **en build**. Conséquences retenues :

- **A28. Les tâches en retard comptent dans la santé.** Une tâche ouverte dont l'échéance est passée fait passer le projet en orange ; une tâche de priorité haute en retard, en rouge. Cela complète A6 (jalons et livraisons), réglable projet par projet (`SeuilsSante.TachesEnRetard`, activé par défaut). Sans cela, un projet en run sans jalon resterait vert malgré des demandes en retard.
- **A29. Les tickets d'un outil de support deviennent des tâches** (révise M8). Un export CSV ou Excel est reconnu à ses en-têtes (référence et titre, puis statut, priorité, échéance ; libellés courants de GLPI, Jira et ServiceNow, en français et en anglais). Un ticket ouvert crée une tâche ; un réimport met à jour la tâche de même référence ; un ticket fermé jamais vu est ignoré. Aucune connexion à l'outil : seulement l'export, comme pour Outlook.
- **A30. Le préréglage Kanban passe en phase 2**, avec le cycle en V et les sprints. Les projets en run restent en méthode « Libre » d'ici là.
- **A31. Budget du run suivi par lot d'évolutions** (à confirmer). Chaque lot d'évolutions est une ligne budgétaire en jours (prévu = chiffrage du lot) ; le support n'est pas budgété. L'import CSV de budget reconnaît déjà une colonne « Lot ». En phase 2, chaque lot sera relié à sa livraison et à sa recette.

**Questions ouvertes**
- Quel outil de tickets, et quelles colonnes contient son export ? Un exemple d'export anonymisé permettra de vérifier la reconnaissance.
- Faut-il une alerte de santé quand **un lot** dépasse son chiffrage, même si le total du projet reste sous le prévu ? Le CDC ne juge que le budget global du projet.

### Contexte réel de l'utilisateur (02/12/2026)

L'utilisateur est chef de projet chez **AidImpact**, éditeur d'**AidPortfolio**, application web de gestion de projets, de contrats et de mesure d'impact pour des ONG et des fondations. Ses projets sont ses clients : **ACF** (Action contre la Faim), **FHW**, **IECD** (Institut Européen de Coopération et de Développement), **GARDP** (Global Antibiotic Research and Development Partnership), **Windler**, **Agronutrition** (entreprise, seule non-ONG) et **RSF**.

- **A32. Un projet par client, découpé en modules ; mode Run ou Build.** Exemple : ACF a deux modules, **AMS** (gestion des opportunités et des contrats) et **PIFI** (partie financière). Jalons, lots d'évolutions et tâches se rattachent à un module ; la fiche se filtre par module (un élément sans module concerne tout le projet). Le mode reprend les mots de l'utilisateur : Run (support et évolutions), Build (déploiement). La colonne « Module » ou « Composant » d'un export de tickets range la tâche dans le bon module.
- **A33. Données de démonstration** refaites autour des 7 clients et d'un quotidien d'éditeur (tickets, lots d'évolutions, paramétrage, reprise de données, recette, mise en production, COPIL). Tout est fictif ; les interlocuteurs sont désignés par leur rôle et les domaines de messagerie sont en `.example`, pour ne fabriquer ni noms ni adresses réels.

**À confirmer** : nom complet de FHW, de Windler et de RSF (Reporters sans frontières ?) ; domaines de messagerie réels des clients (à saisir dans Réglages, Clients) ; libellés préférés pour « Livraison » (mise en production ?) et « Avenant » (devis ? bon de commande ?).

### Vocabulaire et design (02/12/2026)

- **A34. Vocabulaire de l'utilisateur.** Une livraison s'appelle **MEP** (mise en production) ; un budget en plus du contrat est un **devis** ou un **avenant**, signé ou non (seuls les signés comptent dans le prévu) ; un **PV** (de recette) se pose comme jalon. L'outil de tickets est **Jira** : les exports en français (Clé de ticket, Résumé, Statut, Priorité, Composants, Date d'échéance ; Terminé(e), Plus haute) et en anglais (Issue key, Summary, Component/s, Due Date ; Won't Do) sont reconnus ; un vrai export, à fournir depuis le bureau, confirmera les colonnes exactes.
- **A35. Noms complets** : FHW = Fondation Hans Wilsdorf ; RSF = Reporters sans frontières ; Windler = Jakob und Emma Windler-Stiftung (confirmé).
- **A36. Design « verre » façon macOS 27** (demande de l'utilisateur, qui tranche l'évolution prévue au CDC §10) : chaque élément est une tuile translucide (flou, reflet de bord, ombre douce), barre latérale flottante, onglets segmentés, boutons en capsule, panneau et palette en verre. Écarts assumés avec le brief initial : le fond d'écran est un **dégradé très discret** (seul dégradé de l'application, indispensable pour qu'un verre se lise) alors que le CDC interdisait les dégradés décoratifs ; remplaçable par un aplat en changeant le seul jeton `--wallpaper`. Garde-fous conservés et testés : contraste AA mesuré sur le pire fond (texte, texte secondaire, accent à 4,5:1 ; contour des champs à 3:1), vert/orange/rouge réservés à la santé, repli opaque si l'utilisateur réduit la transparence de Windows ou si le moteur ne sait pas flouer, thème à contraste élevé, animations réduites. Polices inchangées (Segoe UI Variable, CDC §10) : les polices d'Apple ne sont pas disponibles sous Windows.
- **A37. Modules réservés à ACF** (confirmé) : les autres clients n'ont pas de sous-projets ; leurs besoins métiers diffèrent mais ils n'ont pas de modules. Les données de démonstration ne donnent plus de modules qu'à ACF (AMS, PIFI).
- **A38. Statuts réels du Jira d'AidImpact** (relevés par le connecteur Jira, en lecture seule) : workflow numéroté « 00- A Estimer » … « 9- Terminé ». Le numéro est ignoré à l'import. Sont comptés **terminés** : « 9- Terminé » et « 8- Livré en prod » (plus rien à faire côté chef de projet, bien que Jira le classe « En cours »). « 6- Livré en preprod » et « 3- A déployer en recette » restent **ouverts**. À confirmer par l'utilisateur. Les projets Jira (SOL, UBSW…) ne portent pas les noms des clients de Cockpit : le rattachement se fera par règle (clé de projet → projet Cockpit) quand l'import Jira sera branché.
- **A39. Export Jira réel (4 175 tickets, 692 colonnes, 9 projets Jira)**, testé sur un vrai fichier d'AidImpact (le fichier n'est pas dans le dépôt). Constats et décisions :
  - Un fichier mêle plusieurs projets Jira (ACF, IECD, GAR, FHW, FHWW, WIN, RSF, AGRN, FAGI). Chaque groupe de tickets est rattaché au projet Cockpit correspondant, par ordre : **mot-clé** du projet Cockpit (= clé ou nom Jira), **même nom** (projet ou client), **nom proche** (« Fondation Hans Wilsdorf - WEB » → FHW, « Fondation Windler » → Windler, « AGRO » → Agronutrition). Deux projets possibles, ou aucun : le groupe est **ignoré et signalé** dans le résumé de la boîte d'entrée (« FAGI → ignoré »), jamais rangé au hasard. Si le fichier ne contient qu'un seul projet Jira, il va dans le projet choisi.
  - Le module (AMS, PIFI) se déduit de la colonne « Composants » si elle existe, sinon des **étiquettes** (`AMS_evolution`, `PIFI_Sprint1`) ou du début du titre (« PIFI - … ») ; si deux modules se disputent un ticket, rien n'est deviné.
  - Dates Jira abrégées lues (« 25/sept./26 12:00 AM », « 25/Sep/26 »). Seules les colonnes utiles sont conservées en base : 18 Mo → 0,6 Mo. Le résumé n'énumère plus les 692 colonnes.
  - Résultat sur le fichier réel : 184 tickets ouverts sur 4 175 (3 931 « 9- Terminé »), 50 échéances, 8 projets Jira sur 9 rattachés.
  - **À trancher** : les tickets « 6- Livré en preprod » (97 au total, dont 59 pour Windler) sont comptés comme tâches ouvertes alors qu'ils attendent une validation du client ; l'utilisateur dira s'ils doivent plutôt devenir des attentes ou être ignorés. Le projet Jira « FAGI » (42 tickets) n'a pas de projet Cockpit connu.
- **A40. Tickets livrés = attente client ; FAGI** (décisions de l'utilisateur). Un ticket « Livré en preprod » ou « Livré en prod » (aussi « Livré en recette », « Mis en prod ») n'est plus une tâche : sa tâche éventuelle est marquée faite et une **attente client** s'ouvre (« Validation de « … » (REF), livré en preprod »), datée de la colonne « Mise à jour » du ticket pour que l'ancienneté soit réelle, donc relancée selon le délai du client. Elle se ferme quand le ticket passe en « 9- Terminé », et la tâche revient si le ticket est renvoyé en développement. Cette règle **remplace** la lecture de A38 qui comptait « 8- Livré en prod » comme terminé. Sur l'export réel : 157 attentes (97 preprod, 60 prod), dont 64 vieilles de plus de 90 jours : la première validation d'un import les fera toutes apparaître en retard. **FAGI** est le 8e projet (le cahier des charges parlait de 8) ; son nom complet reste à donner.
- **A41. Finance recentrée sur l'enveloppe d'évolutions ; process des lots** (décisions de l'utilisateur). (1) Un projet en **build** est estimé et vendu tel quel : plus d'onglet budget, plus d'enveloppe, plus d'alerte budgétaire dans la santé, ni sur le tableau de bord. (2) Pour un projet en **run**, le « budget » devient une **enveloppe d'évolutions** (onglet « Enveloppe », tableau « Enveloppes d'évolutions, en jours » réservé au run) ; la consommation d'enveloppe, notamment sur RSF, reste suivie avec les seuils 85 % et 100 %. (3) Un **lot d'évolutions** suit le process : souhaits regroupés par le client → estimation interne → estimation à valider par le client → devis transmis → devis signé. Seuls les lots **signés** comptent dans l'enveloppe, comme les avenants (A8) ; un lot saisi avant cette décision est réputé signé. (4) Dans Jira, « 03- Estimation à valider client » devient une attente client, comme une livraison (A40). Non fait, à décider : ouvrir automatiquement une attente quand un lot passe à « Estimation à valider » ou « Devis transmis » ; rattacher un lot à ses tickets Jira (un lot est-il une étiquette, une epic, une version ?).
- **A42. Livraison de l'application Windows, sans accès à l'ordinateur de l'utilisateur.** La session cloud n'a pas pu se connecter au PC (aucun dossier partagé par Claude Desktop). L'application est donc construite et vérifiée par GitHub Actions sur un vrai Windows (`.github/workflows/windows.yml`) : tests .NET (dont SQLCipher natif) et interface, paquet autonome win-x64 (aucun .NET à installer), puis **lancement réel de `Cockpit.exe --verifier`** avec un dossier de données jetable (variable `COCKPIT_RACINE`) : fenêtre, WebView2, clé DPAPI, base chiffrée et premier aller-retour du pont. Cible Windows 10 1903 (18362) et plus : une cible 19041 faisait tirer tout le Windows App SDK par MsgReader. Le paquet n'est pas signé numériquement : un antivirus ou AppLocker d'entreprise peut le bloquer. Reste à faire : dossier de dépôt surveillé, Ctrl+Alt+N, verrouillage après inactivité, rappel de 8 h 45, Mica, relances (phase 3), signature du code et MSIX (phase 4).
- **A43. Réponses de l'utilisateur et mises à jour.** (1) Un lot qui passe à « Estimation à valider par le client » ou « Devis transmis » **ouvre automatiquement une attente client** (relancée comme les autres) ; elle se ferme dès que le lot change d'étape. (2) Un lot est repéré dans Jira par une **étiquette** (champ « Étiquette Jira du lot ») : les tickets ouverts qui la portent sont comptés dans le lot ; les étiquettes des tickets sont conservées sur leurs tâches. (3) Le rappel « Importer les mails du matin » est à **9 h** (et non 8 h 45, valeur du cahier des charges §10) ; réglable dans le profil (`HeureRappelImport`, pas encore dans l'écran Réglages) ; il ne se déclenche qu'un jour ouvré, une fois, et seulement si rien n'a été importé ce jour-là ; l'application doit être ouverte. (4) **Mises à jour manuelles** : remplacer les fichiers de l'application par ceux de la dernière « Release » ; données séparées dans le profil, copie de sécurité automatique de la base avant la première ouverture d'une nouvelle version, refus clair d'ouvrir une base plus récente ; aucune vérification réseau. MSIX signé en phase 4. (5) L'utilisateur cherchera des pages GitHub de référence pour le design ; les variables visuelles sont toutes dans `ui/src/styles/tokens.css`, ce qui isole un changement de design.
- **A44. Thème « Apple » et palette Ivory Taupe** (images de référence fournies par l'utilisateur : fiche « Apple » de getdesign.md et palette « Ivory Taupe »). **Remplace l'accent brun des maquettes v1** (écart assumé, demandé par l'utilisateur). Clair : fond ivoire `#FAF6EC` en dégradé doux vers le sable `#E6D8C8` et une pointe de taupe `#A89A8C`, tuiles blanches en verre, encre `#1D1D1F`, texte secondaire taupe foncé `#5C554D`, **un seul bleu d'action `#0066CC`** (boutons principaux, liens, jauges d'enveloppe). Sombre : bruns `#1C1A18` à `#34312D` (clin d'œil au `#3A3732` de la palette), texte `#F5F5F7`, bleu d'action `#4DA3FF` (texte) et `#0A6FD8` (boutons). Le vert, l'orange et le rouge restent réservés à la santé des projets. Titres à l'interlettrage resserré. Police inchangée (Segoe UI Variable : SF Pro n'est pas disponible sous Windows). Contrastes AA contrôlés par test sur le pire fond. Tout tient dans `ui/src/styles/tokens.css`.
- **A45. Retours du premier essai sur le PC de l'utilisateur (0.1.6).** (1) « Créer un projet » était introuvable : bouton discret du seul Tableau de bord, sans explication qu'un projet exige un client. Ajout d'un **guide « Bienvenue dans Cockpit »** (clients, projets, import) tant qu'aucun projet n'existe, d'un bouton **« + Projet »** permanent dans la barre latérale, et d'un bouton « Créer un projet » grisé tant qu'il n'y a aucun client. (2) **Reprise d'une boîte mail** : import d'un **dossier entier** et envoi par **lots** (20 fichiers ou 24 Mo) avec progression, formats non lus signalés ; mesure : 1 000 mails importés en 4 s, boîte d'entrée de 650 Ko. Chaque mail reste à valider un par un (règle du CDC : rien n'est classé sans validation) ; l'import `.pst` et une validation en bloc des propositions sûres ne sont **pas faits** et restent à décider.
- **A46. Logo et icône de l'application** (absente en 0.1.7). Logo proposé, à remplacer si l'entreprise fournit le sien : carré arrondi bleu d'action `#0066CC` en dégradé léger, cadran blanc (arc et aiguille) évoquant un tableau de bord. Source unique `assets/logo/cockpit.svg` ; `cockpit.ico` (16, 24, 32, 48, 64, 128, 256 px) pour l'exécutable, la fenêtre et la barre des tâches ; même dessin en marque de la barre latérale. Le logo d'AidImpact ou d'AidPortfolio n'est pas utilisé : il n'a pas été fourni et n'est pas inventé.
- **A47. Style plat, champs alignés, infobulles de démarrage** (retours de l'utilisateur sur la 0.1.8). (1) **Style plat, sobre** « pour le moment » : surfaces pleines, filet d'un ton, aplat ivoire, aucun flou, reflet ni dégradé ; barre latérale en colonne pleine hauteur, onglets soulignés, boutons de 8 px de rayon. Les jetons `--verre*` sont conservés avec des valeurs opaques : rendre de la transparence ramène le verre. (2) **Boutons bleus** : états explicites et indépendants du thème (survol plus foncé, appui, focus, désactivé grisé et lisible au lieu d'un bleu pâle, thème sombre, contraste élevé de Windows). (3) **Champs côte à côte** (seuils de santé…) : libellé, saisie, aide et erreur alignés sur les mêmes lignes (sous-grille), une colonne sur fenêtre très étroite ; aucune superposition géométrique détectée par un contrôle automatique à 4 tailles de fenêtre et 2 polices, mais les saisies étaient décalées d'une ligne selon la longueur du libellé, ce qui en donnait l'impression. (4) **Infobulles « ? » discrètes** sur les champs de projet, client, profil et lot, sur « Projets » dans la barre latérale et sur chaque étape du guide de démarrage, qui compte maintenant quatre étapes dans l'ordre : adresses, clients, projet, import.
- **A48. Lecture des archives Outlook (.pst, .ost)**, demandée par l'utilisateur (avancée de la phase 3 à la phase 1). Voir [`docs/decisions/0002-lecture-pst.md`](decisions/0002-lecture-pst.md). Bibliothèque XstReader.Api (MS-PL) ; archive jamais copiée ni modifiée ; choix par le sélecteur de Windows, chemin seul autorisé ensuite ; dossiers de courrier à cocher, date de départ (3 mois), un seul import annulable en bloc, adresses SMTP, avancement en direct. Chaque message reste à valider. **Non fait** : validation en bloc des propositions sûres (écart avec la règle « rien n'est classé sans validation », à décider). **Vérifié** sur des archives d'essai, pas encore sur celles de l'utilisateur.
- **A49. Livraisons, PV et facturation** (demande de l'utilisateur). Tout jalon dont le libellé contient « livraison », « livraisons », « à livrer » ou « livrer » (hors jalons de PV, hors « livré ») ou qui est une MEP **appelle un PV**, de recette ou de MEP : le type est déduit du libellé (« recette » → recette ; « MEP », « production » ou jalon MEP → MEP ; sinon recette) et modifiable. Circuit : PV à émettre (livraison passée ou marquée atteinte) → **PV envoyé** (une **attente client** « Signature du PV… » s'ouvre et est relancée comme les autres) → **PV signé** (l'attente se ferme) → **rappel « dire à Julie de facturer »** avec le message prêt à copier → **facturation demandée**. Retour d'une étape possible à tout moment. Exceptions par livraison : « Pas de PV » et « Livraison facturable » décochée. Le prénom de la collègue qui facture se règle dans le profil (« Collègue qui facture ») ; vide : « la facturation ». Le message n'est **jamais envoyé** par Cockpit : il se copie. Un devis porte maintenant un **numéro**, une date et un montant facultatifs, et une livraison peut être **liée à son devis**. Les rappels apparaissent dans « Livraisons et facturation » à Aujourd'hui, le plus ancien d'abord ; l'état de chaque livraison est visible dans le planning de la fiche. **Pas encore fait** : lecture automatique des devis et PV (voir A50), facturation côté Julie (hors périmètre), impact des PV en retard sur la santé du projet (non demandé).
