# Cahier des charges – Application desktop de pilotage multi-projets

Dec 1, 2026 · @Léopold

## 1. Contexte, objectifs et périmètre

L'application (nom de travail : **Cockpit**) est un outil desktop Windows qui permet à un chef de projet de piloter 8 projets en parallèle depuis un seul écran, à partir de données qu'il importe lui-même.

**Contexte.** Les informations utiles (échanges clients, décisions, échéances, budgets) sont dispersées entre Outlook, des captures d'écran et des fichiers. Le chef de projet reconstitue chaque lundi une vue d'ensemble à la main, et les relances clients dépendent de sa mémoire.

**Objectifs mesurables**

- Voir en moins de 30 secondes ce qui est prioritaire aujourd'hui, tous projets confondus.
- Préparer la réunion du lundi matin en moins de 15 minutes, contre une reconstitution manuelle.
- Ne laisser aucune relance client sans suite : tout échange en attente est visible et daté.
- Importer un export Outlook ou une capture en moins d'une minute, sans ressaisie.

**Dans le périmètre (v1)**

- Mono-utilisateur, 8 projets actifs, Windows 10 et 11.
- Imports manuels : exports Outlook, captures d'écran, fichiers CSV.
- Tableau de bord deadlines et budgets, to-dos de tests et livraisons, préparation du lundi, relances proactives.
- Fonctionnement hors ligne complet sur un seul poste. La synchronisation entre appareils est réservée à la phase 4 et dépend de l'accord de la DSI sur le stockage partagé ; la synchronisation en temps réel entre modules, elle, est incluse dès la phase 1.

**Hors périmètre (v1)**

- Connexion automatique à Outlook ou à une messagerie (pas d'API, pas de lecture en tâche de fond).
- Envoi automatique d'e-mails : l'application prépare des brouillons, l'utilisateur envoie.
- Multi-utilisateur, partage avec les clients, application mobile.

**Hypothèses à confirmer** : version d'Outlook utilisée (classique ou nouvelle), formats d'export autorisés par la politique de sécurité de l'entreprise, devise unique ou multiples pour les budgets.

## 2. Utilisateur cible et principes directeurs

L'utilisateur est un chef de projet qui traduit des besoins clients en spécifications et coordonne des livraisons sur 8 projets simultanés. Il travaille sous interruptions permanentes et a besoin d'une réponse immédiate à une seule question : « que dois-je traiter maintenant ? ».

**Scénarios d'usage clés**

| Moment | Scénario | Résultat attendu |
| --- | --- | --- |
| Matin, 9 h | Ouvrir l'application | Vue « Aujourd'hui » : actions du jour, échéances proches, relances à faire |
| Au fil de la journée | Glisser un export Outlook ou une capture | Échanges classés par projet, actions et dates proposées |
| Vendredi soir ou lundi 8 h | Préparer la réunion du lundi | Dossier de réunion généré pour les 8 projets |
| Avant une livraison | Suivre les tests | Checklist de recette avec statut par test |

**Principes directeurs**

1. **Le projet est l'unité centrale.** Toute donnée (mail, tâche, budget, décision) appartient à un projet, sauf dans la boîte d'entrée.
2. **Zéro friction à l'entrée.** Glisser-déposer d'abord, classement ensuite ; l'application propose, l'utilisateur valide en un geste.
3. **Local d'abord.** Les données restent sur le poste, chiffrées. L'application fonctionne sans réseau.
4. **Proposer, ne jamais agir seule.** Aucun envoi, aucune suppression sans validation explicite.
5. **Sobriété.** Un écran = une question. Pas de configuration obligatoire avant la première utilisation.

## 3. Module d'import : exports Outlook et captures

L'import est le seul canal d'entrée des données : tout ce qui arrive passe par une boîte d'entrée unique, où l'application propose un classement que l'utilisateur valide d'un geste.

**Sources acceptées**

| Source | Formats | Données extraites |
| --- | --- | --- |
| Mails Outlook | .msg et .eml par glisser-déposer depuis Outlook ; .pst en import par lot | Expéditeur, destinataires, date, objet, corps, pièces jointes, identifiant de fil |
| Calendrier Outlook | .ics, .csv | Réunions, dates, participants |
| Captures d'écran | .png, .jpg, collage depuis le presse-papiers (Win+Maj+S) | Texte par OCR local, dates et montants repérés |
| Budgets et plannings | .csv, .xlsx | Lignes budgétaires, jalons, montants |

**Chaîne de traitement**

1. **Dépôt** : glisser-déposer sur la fenêtre, sur l'icône de la barre des tâches, ou collage de capture (Ctrl+V).
2. **Analyse locale** : lecture du fichier, OCR des images, détection de langue, extraction des dates, montants et demandes explicites (« merci de confirmer avant le 12 »).
3. **Proposition de classement** : projet probable (déduit du domaine de l'expéditeur, des mots-clés et des échanges déjà classés), type d'élément, actions et échéances suggérées.
4. **Validation** : accepter, corriger le projet, ou ignorer ; Entrée valide, Tab passe au suivant.
5. **Archivage** : l'original est conservé intact, rattaché au projet, et reste retrouvable par recherche plein texte.

**Règles de fonctionnement**

- Déduplication : un mail déjà importé est reconnu par son identifiant de message ou son empreinte, et n'est jamais créé deux fois.
- Apprentissage simple : chaque correction de projet crée une règle visible et modifiable (par exemple, domaine client → projet).
- Réversibilité : chaque import est journalisé et annulable en bloc pendant 30 jours.
- Confidentialité : l'OCR et l'extraction s'exécutent sur le poste ; aucune donnée n'est envoyée à un service externe en v1.
- Import par lot : un .pst volumineux se traite en tâche de fond avec une barre de progression, sans bloquer l'interface.

## 4. Tableau de bord : deadlines et budgets

Le tableau de bord affiche les 8 projets sur un seul écran, triés par urgence, et répond à deux questions : qu'est-ce qui est en retard ou va l'être, et quel budget est en train de dériver.

**Composition de l'écran**

| Zone | Contenu | Interaction |
| --- | --- | --- |
| Bandeau haut | Date du jour, nombre d'actions du jour, d'échéances sous 7 jours, de relances à faire | Clic = filtre la vue |
| Grille des 8 projets | Une carte par projet : nom, client, indicateur de santé, prochaine échéance, jauge budget | Clic = ouvre la fiche projet |
| Frise des échéances | Jalons et livraisons des 6 prochaines semaines, tous projets, à l'échelle | Survol = détail ; clic = ouvre l'élément |
| Panneau budgets | Prévu, consommé, reste à faire et écart par projet, avec seuils | Tri par écart ; export CSV |

**Règle de l'indicateur de santé** (seuils paramétrables par projet)

| État | Condition |
| --- | --- |
| Rouge | Échéance dépassée, ou budget consommé supérieur à 100 % du prévu, ou livraison bloquée par un test en échec |
| Orange | Échéance sous 5 jours ouvrés avec tâches ouvertes, ou budget consommé supérieur à 85 %, ou relance client en retard |
| Vert | Aucune des conditions ci-dessus |

**Données budgétaires par projet** : budget initial, avenants, consommé (jours ou euros, saisi ou importé en CSV), reste à faire estimé, et projection de fin = consommé + reste à faire. L'écart est affiché en valeur et en pourcentage.

**Exigences**

- Chaque indicateur explique sa couleur au survol (« orange : budget à 88 % »), sans calcul caché.
- Les chiffres sont toujours datés (« mis à jour le 28/11 ») pour signaler une donnée périmée.
- Le tableau de bord s'affiche en moins d'une seconde avec 8 projets et 5 000 éléments.

## 5. Gestion des to-dos : tests et livraisons

Le module relie chaque to-do à ce qu'elle sert : une exigence fonctionnelle, un test de recette ou une livraison. Une livraison ne passe « prête » que lorsque ses tests sont validés.

**Trois types d'éléments**

| Type | Rôle | Champs principaux |
| --- | --- | --- |
| Tâche | Action à faire | Titre, projet, échéance, priorité, source (mail ou capture), responsable |
| Test | Cas de recette lié à une exigence | Scénario, résultat attendu, résultat obtenu, preuve (capture), version testée, statut |
| Livraison | Lot livré à une date | Date prévue, contenu (exigences et tests liés), destinataire client, statut |

**Cycle de vie d'un test** : À préparer, Prêt, En cours, puis OK ou KO. Un test KO crée automatiquement une tâche de correction, liée au test ; une fois corrigée, le test repasse en Revalidation.

**Règles de livraison**

- Une livraison affiche sa jauge de préparation : tests OK sur tests prévus (par exemple 14 sur 18).
- Elle ne peut pas passer « prête » s'il reste un test KO ou non joué ; l'utilisateur peut forcer, avec un motif consigné.
- À la date de livraison, l'application propose un brouillon de message au client, avec le résumé des tests validés.

**Vues et saisie rapide**

- Vue **Aujourd'hui** : tâches, tests et livraisons à traiter, tous projets, triés par priorité puis échéance.
- Vue **Recette** par projet : liste des tests avec filtre par statut et preuve jointe à chaque résultat.
- Vue **Livraisons** : calendrier des livraisons à venir et leur taux de préparation.
- Saisie rapide par raccourci global (Ctrl+Alt+N) : un titre suffit, le reste est complété plus tard.
- Création depuis une capture : une capture d'anomalie devient un test KO avec sa preuve jointe.

## 6. Préparation de la réunion hebdomadaire du lundi

L'application assemble seule le dossier de la réunion du lundi matin, puis guide la réunion projet par projet et consigne décisions et actions en direct.

**Déclenchement** : génération automatique le vendredi à 16 h et le lundi à 7 h 30 (horaires modifiables), ou à la demande. Le dossier couvre la période depuis la réunion précédente.

**Contenu de la fiche de chaque projet** (une page maximum)

| Bloc | Contenu |
| --- | --- |
| Santé | Indicateur vert, orange ou rouge, avec la raison |
| Depuis lundi dernier | Mails importés, tâches terminées, tests passés, livraisons faites |
| Échéances | Jalons et livraisons des 14 prochains jours |
| Blocages et risques | Tâches en retard, tests KO, dépendances client |
| Budget | Consommé, reste à faire, écart |
| À décider | Questions ouvertes issues des mails et des notes précédentes |
| Relances | Échanges clients sans réponse, avec leur ancienneté |

Les projets sont ordonnés du plus critique au plus serein, pour traiter l'essentiel en premier. Une première page synthétise les 8 projets en un tableau.

**Mode réunion**

1. Parcours des projets un par un, avec un chronomètre par projet (5 minutes par défaut).
2. Zone de notes et de décisions à côté de la fiche, saisie au clavier.
3. Création d'une action en direct (Ctrl+Entrée) : titre, projet, échéance, elle rejoint la vue Aujourd'hui.
4. Fin de réunion : compte rendu généré avec décisions, actions et responsables.

**Sorties** : texte brut prêt à coller dans un e-mail (format par défaut), PDF ou Word sur demande. Le compte rendu est archivé dans chaque projet et sert de base au dossier de la semaine suivante.

## 7. Relances proactives et priorités du jour

Chaque matin, l'application désigne les clients à relancer en priorité, explique pourquoi, et prépare le message ; l'utilisateur relit et envoie depuis Outlook.

**Ce qui déclenche une relance**

- Un mail envoyé resté sans réponse au-delà du délai du client (3 jours ouvrés par défaut).
- Un élément attendu du client : validation de livrable, résultat de recette, information, avenant, signature.
- Une échéance proche qui dépend d'une réponse client non reçue.

**Score de priorité du jour** (poids par défaut, modifiables dans les réglages)

| Critère | Poids | Lecture |
| --- | --- | --- |
| Proximité de l'échéance qui dépend de la réponse | 40 % | Plus l'échéance est proche, plus le score monte |
| Ancienneté de l'attente | 25 % | Nombre de jours ouvrés sans réponse |
| Santé du projet | 20 % | Rouge avant orange avant vert |
| Poids du client | 15 % | Niveau défini par l'utilisateur dans la fiche client |

Le score classe les relances ; il n'est jamais caché. Chaque carte affiche sa raison en une phrase : « Livraison du 12/12 dépend de cette validation, sans réponse depuis 6 jours. »

**File « Relances du jour »**

1. Cinq cartes au maximum (réglable), triées par score, pour éviter la liste infinie.
2. Chaque carte montre le client, le projet, le dernier échange, l'ancienneté de l'attente et un brouillon prêt.
3. Actions en un clic : copier le brouillon, ouvrir un message prérempli dans Outlook, reporter de 1, 3 ou 7 jours, marquer comme reçu.
4. Trois niveaux d'insistance (rappel courtois, relance ferme, escalade vers un responsable), proposés selon le nombre de relances déjà faites.

**Brouillons** : modèles en français par niveau, avec champs remplis automatiquement (prénom, objet d'origine, élément attendu, date butoir). Aucun envoi sans validation de l'utilisateur.

**Notifications** : un récapitulatif Windows à l'heure choisie (9 h par défaut), et une alerte immédiate uniquement pour un cas critique. Pas d'autre notification.

**Limite assumée** : comme l'application ne lit pas la messagerie, elle détecte une réponse client seulement après import. Elle affiche donc la fraîcheur des données (« dernier import : hier 17 h ») et rappelle d'importer avant de relancer, pour éviter de relancer un client qui a déjà répondu.

**Suivi des mails envoyés.** Pour savoir qu'un client n'a pas répondu, Cockpit importe aussi les éléments envoyés, par le même geste que les mails reçus.

- Import : chaque matin, les Éléments envoyés de la veille rejoignent le dossier de dépôt. Cockpit distingue envoyé et reçu grâce à vos adresses d'expéditeur, saisies au premier lancement.
- Rattachement : les mails d'un même fil sont regroupés par les identifiants de réponse des en-têtes et, à défaut, par l'objet nettoyé de « RE: » et « TR: ».
- Ouverture d'une attente : un mail envoyé à un client est proposé comme « en attente de réponse », case pré-cochée si le texte contient une question ou une formule de demande (« pouvez-vous », « merci de confirmer »). L'utilisateur coche ou décoche à la validation ; aucune relance ne démarre sans cette validation.
- Clôture : un mail reçu d'un contact du client dans le même fil clôt l'attente, après confirmation en un geste. Une réponse d'un collègue interne ne la clôt pas ; une réponse automatique d'absence est ignorée.
- Délais : comptés en jours ouvrés (section 16), à partir de la date d'envoi.
- Fiabilité : si les mails reçus ne sont pas importés depuis plus d'un jour ouvré, la relance affiche « à vérifier » au lieu de proposer de relancer.

## 8. Architecture logicielle et synchronisation

L'architecture est locale d'abord : une base chiffrée sur le poste est la source de vérité, et les modules communiquent par événements internes, de sorte qu'un import met à jour le tableau de bord, les to-dos et les relances sans action de l'utilisateur.

&#91;embedded content: architecture · 3 couches, 1 bus d'événements, 2 flux externes\]

Un import déclenche un événement ; le bus met à jour les relances, les to-dos et le tableau de bord, et seul le journal d'opérations quitte le poste, chiffré.

**Choix techniques recommandés**

| Couche | Choix | Raison |
| --- | --- | --- |
| Interface | .NET 8 (hôte WPF ou WinUI 3) avec WebView2 ; interface en React et Tailwind | Itérations rapides avec Claude Code, rendu soigné avec le skill unslop, mode sombre ; l'hôte .NET garde l'OCR, les notifications et la fenêtre natifs de Windows |
| Logique métier | Services d'application et domaine isolés de l'interface | Testable, réutilisable si une version web ou mobile voit le jour |
| Stockage | SQLite chiffré (SQLCipher, AES-256), recherche plein texte FTS5 | Un seul fichier, hors ligne, rapide, sauvegardable |
| Import | MimeKit (.eml), lecteur .msg, lecteur .pst, OCR Windows.Media.Ocr | Traitement 100 % local, aucune dépendance réseau |
| Tâches de fond | Service planifié interne | Génération du dossier du lundi, calcul des relances, sauvegardes |
| Distribution | Paquet MSIX avec mise à jour automatique | Installation et mises à jour sans droits administrateur lourds |

Le skill unslop cible des interfaces web (HTML, CSS, React, Tailwind) et non les interfaces XAML : l'interface est donc en web, hébergée dans une fenêtre Windows par WebView2, et le code .NET reste en charge des imports, de la base et des notifications. Alternative évaluée : Tauri (hôte Rust et WebView2), plus léger, mais l'OCR Windows et la lecture des fichiers .msg et .pst y sont moins directs qu'en .NET.

**Synchronisation fluide**

1. **Entre modules (temps réel)** : chaque action émet un événement (« mail importé », « test passé KO », « échéance décalée ») ; les vues s'abonnent aux données qu'elles affichent et se rafraîchissent sans rechargement.
2. **Entre appareils (différée, phase 4)** : chaque modification est enregistrée dans un journal d'opérations horodaté. Les appareils échangent des segments de journal chiffrés via un dossier synchronisé approuvé par l'entreprise (OneDrive ou SharePoint) ; aucun serveur à héberger en v1.
3. **Conflits** : règle « dernière modification gagne » par champ ; pour les notes de réunion, les deux versions sont conservées et proposées à la fusion. Un journal des conflits est consultable.
4. **Pièces jointes** : stockées par empreinte (une même pièce n'est stockée et synchronisée qu'une fois).
5. **Évolution** : le journal d'opérations permet d'ajouter plus tard un serveur de synchronisation léger sans changer le modèle.

**Sécurité** : clé de chiffrement protégée par Windows Hello ou DPAPI ; sauvegarde quotidienne chiffrée avec conservation de 30 jours ; verrouillage automatique après inactivité ; journal d'audit des imports et des exports.

## 9. Modèle de données

Le modèle tourne autour du projet : tout élément lui est rattaché après validation, et chaque modification passe par le journal d'opérations.

| Entité | Attributs clés | Liens |
| --- | --- | --- |
| Projet | Nom, statut, dates, budget initial, seuils d'alerte | Un client ; plusieurs éléments, échanges, jalons, lignes budgétaires |
| Client et contact | Nom, domaine de messagerie, poids, délai de relance | Plusieurs projets ; plusieurs contacts |
| Échange | Type (mail, capture), date, expéditeur, objet, texte, empreinte, fil | Un projet ; pièces jointes ; relance associée |
| Élément | Type (tâche, test, livraison), titre, statut, priorité, échéance | Un projet ; exigence ; échange source ; livraison parente |
| Exigence | Référence, description fonctionnelle, version | Tests et livraisons qui la couvrent |
| Jalon | Libellé, date, type | Un projet ; livraison |
| Ligne budgétaire | Libellé, prévu, consommé, reste à faire, date de mise à jour | Un projet |
| Relance | Élément attendu, date de départ, niveau, état, brouillon | Échange d'origine ; client ; projet |
| Réunion | Date, notes, décisions | Fiches projet ; actions créées |
| Règle de classement | Condition (domaine, mot-clé), projet cible | Créée par correction de l'utilisateur |
| Import | Date, source, nombre d'éléments, état | Échanges créés ; annulable en bloc |
| Opération | Identifiant, horloge, entité, champ, valeur, appareil | Base de la synchronisation et de l'audit |

**Principes**

- Identifiants uniques globaux (UUID), pour fusionner sans collision entre appareils.
- Suppression logique : un élément supprimé reste récupérable 30 jours.
- Les originaux (mails, captures) ne sont jamais modifiés ; seules les métadonnées de classement le sont.

## 10. UX/UI minimaliste type Apple

L'interface vise la clarté de l'écosystème Apple dans le langage natif de Windows 11 : peu d'éléments, beaucoup d'espace, une seule couleur d'accent, et des gestes rapides au clavier.

**Navigation**

- Barre latérale fine à gauche : Aujourd'hui, Tableau de bord, Projets (les 8, avec leur indicateur de santé), Boîte d'entrée, Réunion, Relances.
- Un écran = une question. Le détail s'ouvre dans un panneau latéral, jamais dans une fenêtre bloquante.
- Palette de commandes (Ctrl+K) : atteindre un projet, créer une tâche ou lancer un import en tapant quelques lettres.

**Règles visuelles**

| Sujet | Règle |
| --- | --- |
| Typographie | Segoe UI Variable ; 4 tailles seulement (titre, sous-titre, corps, annotation) ; deux graisses |
| Couleur | Fond neutre, une couleur d'accent ; vert, orange et rouge réservés à l'état de santé des projets |
| Espace | Grille de 8 px, marges généreuses, pas de séparateurs superflus |
| Formes | Coins arrondis (8 à 12 px), élévations très légères, matériau Mica de Windows 11 pour la barre latérale |
| Mouvement | Transitions de 150 à 250 ms, utiles seulement (ouverture d'un panneau, validation d'un import) ; réduites si l'utilisateur désactive les animations |
| Thèmes | Clair et sombre, suivant le réglage de Windows |
| Icônes | Un seul jeu, trait fin, toujours accompagnées d'une info-bulle |

**Interactions clés**

- Glisser-déposer partout : un fichier lâché sur la fenêtre ouvre l'import.
- Validation en un geste : Entrée accepte une proposition, Tab passe à la suivante, Retour arrière annule.
- Annulation généralisée (Ctrl+Z) sur classement, suppression et changement de statut.
- États vides utiles : une boîte d'entrée vide dit « Rien à classer » et propose un seul bouton, Importer.
- Messages d'erreur en langage clair, avec une action de reprise (« Ce fichier n'a pas pu être lu. Réessayer ou l'ignorer »).

**Accessibilité et affichage** : navigation complète au clavier, contraste conforme au niveau AA des WCAG, compatibilité avec le lecteur d'écran Narrateur, mise à l'échelle de 100 à 200 % et fenêtre redimensionnable dès 1 280 × 720 pixels.

**Rendu avec le skill unslop.** Les maquettes de Claude Code sont retravaillées avec le skill [unslop](https://github.com/heydamir/unslop), qui audite l'interface, propose une direction visuelle à valider, puis corrige espacements, couleurs, icônes, textes, typographie et mouvement.

- Les règles visuelles ci-dessus servent de brief de départ : la direction proposée par le skill peut les faire évoluer, et l'utilisateur tranche avant toute modification.
- Restent non négociables : lisibilité, contraste AA, vert, orange et rouge réservés à l'état de santé des projets, sobriété (pas de dégradés ni de halos décoratifs).
- Les choix retenus (couleurs, espacements, typographie) sont consignés dans un seul fichier de variables CSS, pour que tous les écrans restent cohérents.
- Installation dans Claude Code : `claude plugin install unslop --marketplace heydamir/unslop`. Le contenu détaillé du skill n'a pas été vérifié pour ce document.

## 11. Exigences non fonctionnelles

| Domaine | Exigence mesurable |
| --- | --- |
| Performance | Démarrage à froid en moins de 3 secondes ; tableau de bord en moins de 1 seconde ; import d'un mail en moins de 2 secondes ; import de 500 mails en moins de 60 secondes ; OCR d'une capture en moins de 5 secondes |
| Volumétrie | 8 projets actifs, jusqu'à 50 000 échanges et 10 Go de pièces jointes sans dégradation visible |
| Disponibilité | Fonctionnement complet hors ligne ; aucune perte de données en cas de coupure ou de plantage (base en mode journal WAL) |
| Sauvegarde | Sauvegarde quotidienne chiffrée, 30 jours conservés ; restauration guidée en moins de 5 minutes |
| Sécurité | Chiffrement AES-256 au repos ; clé protégée par Windows Hello ou DPAPI ; verrouillage après inactivité ; aucun appel réseau sauf la synchronisation de fichiers et la mise à jour |
| Confidentialité | Données clients traitées sur le poste uniquement ; export et suppression d'un client ou d'un projet en une action ; durée de conservation configurable (RGPD) |
| Compatibilité | Windows 10 (22H2) et Windows 11, 64 bits ; Outlook classique et nouvelle version, via les fichiers exportés |
| Installation | Paquet MSIX, installation sans droits administrateur si la politique de l'entreprise l'autorise ; mise à jour automatique |
| Qualité | Tests automatisés sur les règles de santé, de relance et de déduplication ; jeu d'exports Outlook réels anonymisés pour les tests d'import |
| Observabilité | Journal local des erreurs, exportable en un clic pour le support, sans contenu de mails |

## 12. Roadmap, MVP, risques et questions ouvertes

Le livrable se construit en 4 phases, chacune fermée par un critère d'usage réel plutôt que par une liste de fonctions ; les durées sont indicatives, à valider avec l'équipe de développement.

&#91;embedded content: roadmap · 4 phases, 4 critères de sortie\]

Le MVP (phase 1) suffit à remplacer la reconstitution manuelle des informations ; les phases suivantes ajoutent la recette, les relances, puis la synchronisation.

**Risques et parades**

| Risque | Parade |
| --- | --- |
| Les exports Outlook varient selon la version (classique ou nouvelle) | Tester les formats .msg, .eml et le collage de texte dès la phase 1 ; garder un import par copier-coller en secours |
| Le classement automatique se trompe de projet | Validation obligatoire, règles apprenantes visibles, suivi du taux de corrections |
| Données périmées faute de lecture directe de la messagerie | Indicateur de fraîcheur, rappel d'import en fin de journée, import en un geste ; connecteur Outlook à étudier en v2 si l'entreprise l'autorise |
| L'effort d'import décourage l'usage quotidien | Mesurer le temps d'import réel dès le MVP, viser moins d'une minute |
| La politique de sécurité refuse l'installation ou le dossier synchronisé | Valider le paquet MSIX et le stockage partagé avec la DSI avant la phase 4 |
| OCR de qualité variable sur les captures | Texte corrigeable, image originale toujours conservée et consultable |

**Questions ouvertes à trancher**

- [ ] Quelle version d'Outlook, et quels formats d'export la politique de sécurité autorise-t-elle ?
- [ ] Quel espace partagé approuvé utiliser pour la synchronisation entre appareils (OneDrive, SharePoint, autre) ?
- [ ] Budgets en jours, en euros ou les deux, et quelle source (fichier Excel existant) ?
- [ ] Liste des 8 projets, de leurs clients et du poids de chaque client pour le score de relance.
- [ ] Horaires souhaités pour le dossier du lundi et le récapitulatif de 9 h.
- [ ] Faut-il prévoir un connecteur Outlook automatique en v2 ?
- [ ] Nom définitif de l'application.

## 13. Intégration Claude : lecture du travail fait dans vos projets Claude

Cockpit lit le travail réalisé dans vos projets Claude par import local : aucune connexion à claude.ai, aucune clé d'API, aucune donnée envoyée.

**Constat (1er décembre 2026).** À notre connaissance, une application tierce n'a pas de moyen officiel de lire les projets et conversations d'un compte claude.ai : une [demande d'évolution publique](https://claudeissues.com/issue/102612-feature-sanctioned-user-directed-read-access-to-your-own-claude-ai-projects-for) le confirme et rappelle que les conditions d'usage interdisent l'accès automatisé. L'[API de conformité](https://platform.claude.com/docs/manage-claude/compliance-content-data) donne accès aux projets, mais réservée aux administrateurs Claude Enterprise. Les outils non officiels (cookies, points d'accès internes) sont écartés : contraires aux conditions, fragiles, risqués pour le compte.

**Deux canaux d'import, tous deux manuels**

| Canal | Fonctionnement | Quand l'utiliser |
| --- | --- | --- |
| Bloc de synthèse « COCKPIT » | Une consigne ajoutée à chaque projet Claude demande, en fin de session, un bloc structuré (modèle ci-dessous). Cockpit le détecte dans le presse-papiers, ou l'utilisateur le colle (Ctrl+V) dans la boîte d'entrée ; il est rattaché au bon projet d'après son champ « projet ». | Après chaque session de travail significative : environ 10 secondes |
| Archive d'export Claude | Paramètres, Confidentialité, [Exporter les données](https://support.claude.com/en/articles/9450526-export-your-claude-data) ; l'archive est glissée dans Cockpit, qui analyse les conversations en local. Déduplication par identifiant de conversation et date de mise à jour. | Chaque vendredi avant le dossier du lundi, ou pour rattraper un retard |

**Limites connues de l'archive d'export** : elle couvre tout le compte et non un projet ; le lien de téléchargement expire après 24 heures ; les fichiers originaux importés dans Claude n'y figurent pas ; sur un abonnement Team ou Enterprise, un propriétaire de l'organisation doit autoriser l'export. Point à vérifier sur un vrai export : chaque conversation y est-elle rattachée à son projet ? Sinon, le rattachement se fait par règle (titre, mots-clés) validée par l'utilisateur, comme pour les mails.

**Modèle du bloc de synthèse** (consigne à placer dans chaque projet Claude)

```text
[COCKPIT]
projet: <nom du projet>
date: AAAA-MM-JJ
decisions:
- <décision>
actions:
- <action> | <échéance> | <responsable>
questions_ouvertes:
- <question>
attente_client:
- <élément attendu> | depuis le <date>
risques:
- <risque>
[/COCKPIT]
```

**Ce que Cockpit en fait**

- Onglet « Claude » dans chaque fiche projet : dernières sessions, décisions, actions proposées, questions ouvertes.
- Propositions placées dans la boîte d'entrée, validées en un geste : actions en to-dos, décisions et risques au registre, éléments attendus du client en relances.
- Dossier du lundi : un bloc « Travail fait avec Claude cette semaine » par projet.
- Lien vers le projet Claude correspondant, enregistré dans la fiche, pour l'ouvrir en un clic.
- Contenu inclus dans la recherche plein texte.

**Règles**

- Tout ce qui vient de Claude est étiqueté « source : Claude » et reste une proposition tant que l'utilisateur ne l'a pas validée.
- La fraîcheur est affichée (« dernière synthèse Claude : 27/11 »), comme pour les mails.
- Hors périmètre en v1 : lecture automatique de claude.ai, serveur MCP, connecteur Microsoft 365, appels à l'API Anthropic. La conception reste compatible avec un accès officiel en lecture si Anthropic en ouvre un.
- Livraison : phase 2, avec le dossier du lundi.

## 14. Contraintes de la DSI et sources Teams

Aucune intégration automatique avec Outlook ou Teams n'est possible sans l'accord de la DSI ; Cockpit n'en dépend donc pas, car il ne reprend que des gestes que l'utilisateur fait déjà lui-même.

**Ce qui est exclu tant que la DSI ne l'autorise pas** : API Microsoft Graph, complément Outlook, connecteur Microsoft 365, robot ou application Teams, lecture automatique de la messagerie. Toute demande de ce type nécessite un consentement administrateur sur le tenant de l'entreprise.

**Sources Teams et Outlook sans intégration** (gestes utilisateur uniquement)

| Source | Geste | Remarque |
| --- | --- | --- |
| Mails Outlook | Glisser-déposer en .msg ou .eml | Déjà prévu section 3 |
| Invitations et réunions | Glisser-déposer un .ics depuis Outlook | Déjà prévu section 3 |
| Conversations Teams | Capture d'écran (OCR local) ou copier-coller du texte dans la boîte d'entrée | Le texte collé est découpé par message (auteur, heure) ; format à tester sur un vrai fil Teams |
| Comptes rendus de réunion Teams | Import du fichier de résumé ou de transcription, s'il est disponible et autorisé dans l'organisation | À confirmer auprès de la DSI |

**Points à faire valider par la DSI** (ce ne sont pas des intégrations, mais des règles d'usage)

- [ ] Installation d'une application hors catalogue sur le poste géré (paquet MSIX, droits, antivirus).
- [ ] Copie de mails et de pièces jointes hors d'Outlook, dans une base chiffrée locale (règles de classification et de prévention des fuites de données).
- [ ] Dossier synchronisé approuvé pour la synchronisation entre appareils, ou renoncement à cette fonction.
- [ ] Durée de conservation et suppression des données clients dans l'outil.

**Repli si l'installation est refusée** : une version navigateur autonome, ouverte depuis un fichier local, avec les mêmes imports manuels et un stockage dans le navigateur. Elle perd la synchronisation et les notifications Windows.

**Indépendance vis-à-vis de la DSI** : l'intégration Claude de la section 13 ne passe par aucun système de l'entreprise ; elle reste soumise à la politique de l'entreprise sur l'usage de Claude, que l'utilisateur connaît.

## 15. Routine d'import du matin

La solution la plus simple et la plus fiable est un geste de 15 secondes chaque matin ; une automatisation complète n'est possible que dans Outlook classique, et doit être validée par la DSI.

| Option | Fonctionnement | Prérequis | Décision |
| --- | --- | --- | --- |
| 1. Règles Outlook et glisser-déposer | Des règles rangent les mails clients dans un dossier « Cockpit » (ou un dossier par projet). Chaque matin : tout sélectionner dans les Reçus puis dans les Éléments envoyés de la veille, glisser vers le dossier de dépôt de Cockpit | Aucun ; fonctionne dans le nouvel Outlook et dans Outlook classique | Retenue pour la v1 |
| 2. Macro ou script planifié | Enregistre chaque matin les nouveaux mails en .msg dans le dossier de dépôt | Outlook classique uniquement (macros VBA et modèle objet absents du nouvel Outlook) ; macros ou scripts autorisés par la DSI | Option pour la v2, si autorisée |
| 3. Export PST ou CSV par l'assistant d'Outlook | Assistant manuel, plusieurs clics | Aucun | Non retenue : trop lourde |
| 4. Power Automate ou connecteur | Flux cloud qui copie les mails | Accord et consentement de la DSI | Exclue tant que la DSI n'autorise pas |

**Fonctions prévues dans Cockpit**

- Dossier de dépôt surveillé : tout fichier .msg, .eml, .ics ou image déposé est pris en charge automatiquement et placé dans la boîte d'entrée.
- Rappel Windows à l'heure choisie (8 h 45 par défaut) si aucun import n'a eu lieu depuis la veille : « Importer les mails du matin ».
- Import incrémental : les mails déjà vus sont ignorés, avec un compte rendu (« 12 nouveaux, 3 doublons »).
- Recalcul immédiat de la vue Aujourd'hui après import : relances, échéances et santé des projets.

**Objectif mesurable** : routine du matin en moins d'une minute, de l'ouverture d'Outlook à la vue Aujourd'hui à jour.

**À confirmer** : version d'Outlook utilisée (classique ou nouvelle), car elle détermine si l'option 2 est possible.

Sources : [Comparatif nouvel Outlook et Outlook classique (Microsoft)](https://support.microsoft.com/outlook/getstarted/feature-comparison-between-new-outlook-and-classic-outlook) · [Outlook classique pris en charge jusqu'en 2029 au moins (Office Watch)](https://office-watch.com/2026/outlook-new-for-windows-guide/)

## 16. Calendrier de travail : jours ouvrés, fériés et congés

Tous les délais de l'application (relances, échéances, santé des projets, dossier du lundi) se comptent en jours ouvrés, selon un calendrier de travail propre à l'utilisateur.

**Règles confirmées**

- Semaine de travail du lundi au vendredi ; samedi et dimanche non travaillés.
- Jours fériés : calendrier français intégré et calculé hors ligne, soit 11 jours (1er janvier, lundi de Pâques, 1er mai, 8 mai, Ascension, lundi de Pentecôte, 14 juillet, 15 août, 1er novembre, 11 novembre, 25 décembre).
- Congés : saisie d'une période (début, fin), demi-journées possibles, type (congé, RTT, autre absence), modification et suppression à tout moment.

**Effets sur l'application**

- Les délais de relance, les échéances et les jauges se comptent hors week-end, fériés et congés.
- Aucune notification ni relance n'est proposée un jour non ouvré : elles sont reportées au premier jour ouvré, à l'heure habituelle.
- Une échéance qui tombe un jour non ouvré est signalée, avec la proposition de la ramener au dernier jour ouvré précédent (validation requise).
- Dossier du lundi : si le lundi est férié ou en congé, il est généré pour le premier jour ouvré suivant.
- Avant un congé de plus de 2 jours ouvrés : bilan « avant départ » (échéances pendant l'absence, relances à lancer).
- Au retour : vue « Depuis mon départ » (mails importés, échéances passées, relances en retard). Les attentes clients continuent de vieillir pendant le congé, mais aucune relance n'est proposée avant le premier jour ouvré de retour.

**Réglages optionnels** : lundi de Pentecôte travaillé (journée de solidarité) ; jours fériés propres à l'Alsace-Moselle, désactivés par défaut.

**Hors périmètre v1** : congés des clients et de leurs contacts.

## 17. Méthodes de projet : cycle en V, agile et approche libre

Chaque projet choisit sa méthode, mais l'application ne s'enferme dans aucune : une méthode est un préréglage de briques activables, modifiable projet par projet, et l'approche par défaut reste libre.

**Principe**

- Le cœur (projets, échanges, to-dos, budget, relances) ne dépend d'aucune méthode.
- Des briques optionnelles s'y ajoutent : jalons, phases, itérations (sprints), backlog, niveaux de recette, critères de fin (critères de sortie d'une phase ou définition de fini d'un sprint).
- Un projet active les briques dont il a besoin ; les briques désactivées sont masquées, jamais supprimées, ce qui permet de changer de méthode en cours de projet.

**Préréglages** (modifiables, duplicables, et l'utilisateur peut créer les siens)

| Préréglage | Briques activées | Particularités |
| --- | --- | --- |
| Libre (par défaut) | Jalons, to-dos | Aucune structure imposée |
| Cycle en V | Phases (cadrage, spécifications, conception, réalisation, recette, livraison), jalons de fin de phase, niveaux de recette, critères de sortie | Traçabilité exigence, test, livraison ; la recette alimente les livraisons |
| Agile (sprints) | Itérations, backlog, critères de fin | Sprint de durée fixe, 2 semaines par défaut ; objectif, revue et rétrospective |
| Kanban | Backlog, colonnes configurables, limite d'éléments en cours | Pas de dates d'itération |
| Hybride | Toute combinaison | Par exemple cadrage en V puis réalisation par sprints |

**Sprints**

- Un sprint a un nom, des dates, un objectif, un statut (prévu, en cours, terminé) et des éléments rattachés : to-dos, tests, livraison.
- Sa durée se compte en jours ouvrés (section 16) : fériés et congés réduisent la capacité affichée (par exemple « 8 jours ouvrés sur 10 »).
- Création du sprint suivant en un geste, avec la même durée ; les éléments non terminés sont reportés au sprint suivant ou renvoyés au backlog, après validation.
- Suivi simple : éléments terminés sur total, jours ouvrés restants.
- Revue et rétrospective : notes, décisions et actions, ces dernières devenant des to-dos.

**Effets sur les modules**

| Module | Cycle en V | Agile (sprints) |
| --- | --- | --- |
| Tableau de bord | La carte projet montre la phase en cours et le prochain jalon | La carte montre le sprint en cours (jour 6 sur 10, objectif, éléments restants) |
| Santé du projet | Jalon en retard ou critères de sortie non remplis | Fin de sprint proche avec une part élevée d'éléments non terminés (seuil réglable) |
| To-dos et recette | Tests rattachés à un niveau de recette et à une exigence | Éléments rattachés au sprint, validés selon les critères de fin |
| Budget | Suivi par phase | Suivi par sprint ou enveloppe globale |
| Dossier du lundi | Phase, prochain jalon, critères en suspens | Sprint en cours, objectif, restant, décisions de la dernière revue |
| Relances | La fin de phase ou la livraison déclenche l'attente d'une validation client | La revue de sprint déclenche l'attente d'un retour client |

**Ajouts au modèle de données** : méthode du projet (préréglage et briques actives), Phase (nom, ordre, dates, critères de sortie), Itération (nom, dates, objectif, statut), Niveau de recette (nom, ordre), et rattachement facultatif d'un élément à une phase, une itération et un niveau. Un projet libre n'a ni phase ni sprint.

**Hors périmètre v1** : vélocité, burndown détaillé, estimation en points, planification de la charge par personne.

**Livraison** : champ méthode, approche libre et jalons en phase 1 ; cycle en V et sprints en phase 2, avec la recette ; Kanban et préréglages personnalisés en phase 3.
