# 0002 — Lecture des archives Outlook (.pst, .ost)

**Statut** : adopté (phase 3 avancée en phase 1 à la demande de l'utilisateur) · **Décision A48**

## Contexte
L'utilisateur veut reprendre l'historique de sa boîte Outlook. Le cahier des charges ne prévoit que .eml, .msg, .ics, captures, CSV et Excel ;
le .pst avait été repoussé en phase 3. Un export « complet » d'Outlook classique produit un .pst.

## Décision
- Bibliothèque **XstReader.Api 1.0.6** (licence **MS-PL**, permissive, sans dépendance à Office ni à Windows ; netstandard 2.0). Lecture seule.
- L'archive **n'est jamais copiée** dans le coffre (elle peut peser plusieurs Go) ni modifiée : seuls les messages importés le sont, comme pour les .msg.
- L'utilisateur choisit l'archive dans le **sélecteur de fichier de Windows** ; le pont n'accepte ensuite de lire **que ce chemin** (jamais un chemin envoyé par l'interface).
- Il coche les **dossiers** à importer et une **date de départ** (3 mois par défaut). Seuls les dossiers et éléments de **courrier** sont proposés : calendrier, contacts, tâches, notes, journal sont écartés.
- Un **seul import**, annulable en bloc 30 jours, quel que soit le nombre de messages. Dédoublonnage par Message-ID comme pour les autres imports.
- Les adresses d'expéditeur et de destinataires sont lues en **SMTP** (Exchange range sinon des adresses internes « /O=… » qui casseraient la reconnaissance par domaine).
- Chaque message reste **à valider dans la boîte d'entrée** (règle du cahier des charges) ; l'écran prévient au-delà de 1 000 messages.

## Risques et limites
- Projet peu actif (dernière version 2022) : à surveiller. Repli possible : lecture directe par Outlook (COM) ou bibliothèque commerciale.
- Vérifié sur des archives d'essai (OST Exchange, PST) mais **pas sur une archive volumineuse de l'utilisateur** : à confirmer sur ses vrais fichiers.
- Messages chiffrés ou signés (S/MIME), archives protégées par mot de passe : non pris en charge, signalés comme illisibles.
- Pièces jointes de plus de 20 Mo : seul leur nom est conservé. Fils de discussion : reconstitués par les en-têtes lorsque l'archive les contient, sinon par l'objet.
- Dépendance transitive `System.Security.Cryptography.Pkcs` 6.0.1 signalée vulnérable par NuGet : la version 10.x, déjà tirée par MsgReader, la remplace dans notre graphe.
