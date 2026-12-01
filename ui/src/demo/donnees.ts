/**
 * Jeu de démonstration : reprise fidèle des données fictives des maquettes v1
 * (maquettes/src/cockpit-maquette.source.html, « Données fictives »).
 * Ces valeurs simulent ce que le domaine C# calculera dans l'application (santé, ordre, budgets).
 * Aucune donnée réelle.
 */
import type { Action, Budget, EcheanceProche, Echange, Jalon, NiveauSante, ProjetResume, Relance } from "../pont/contrat";

export const AUJOURDHUI = "2026-12-01";
export const SIGNATURE = "Léopold";

const HL: Record<NiveauSante, string> = { rouge: "Rouge", orange: "Orange", vert: "Vert" };

interface Source {
  id: string; nom: string; client: string; sante: NiveauSante; raison: string; ech: [string, string];
  prevu: number; conso: number; raf: number; maj: string; avenants: string;
  since: string; blocage: string; adecider: string; attente: string; decisions: string[];
  echanges: [string, "Reçu" | "Envoyé", string, string][];
}

const SOURCES: Source[] = [
  { id: "p1", nom: "Portail Fournisseurs", client: "Cordier Logistique", sante: "rouge", raison: "Budget consommé à 104 % du prévu (125 j sur 120 j).", ech: ["2026-12-11", "Fin de recette – module Facturation"], prevu: 120, conso: 125, raf: 14, maj: "2026-11-27", avenants: "aucun (DC-07 non signée)",
    since: "4 mails importés, 3 tâches terminées, 5 tests passés.", blocage: "La demande de changement DC-07 n'est pas chiffrée : environ 12 j hors budget.", adecider: "Refuser DC-07 ou demander un avenant ?", attente: "Réponse de Hélène Brun sur DC-07, demandée le 24/11 (5 jours ouvrés).",
    decisions: ["Gel du périmètre Facturation jusqu'à décision sur DC-07 (24/11)."],
    echanges: [["2026-11-30", "Reçu", "TR: Demande de changement DC-07 – impact budget", "Hélène Brun"], ["2026-11-24", "Envoyé", "Demande de changement DC-07 : précisions attendues", "Moi → Hélène Brun"], ["2026-11-20", "Reçu", "Retour sur la maquette Facturation", "Hélène Brun"]] },
  { id: "p2", nom: "Gestion des commandes", client: "Maison Verdier", sante: "rouge", raison: "Livraison v2.3 bloquée : 2 tests KO (T-11 et T-14).", ech: ["2026-12-04", "Livraison v2.3"], prevu: 130, conso: 92, raf: 30, maj: "2026-11-27", avenants: "aucun",
    since: "6 mails importés, 4 tâches terminées, 9 tests passés.", blocage: "T-14 : erreur 500 à la création avec quantité maximale. T-11 : TVA incorrecte sur remise.", adecider: "Reporter la livraison au 08/12 ou livrer sans le lot Avoirs ?", attente: "Aucune attente client.",
    decisions: ["Recette menée sur l'environnement de pré-production (27/11)."],
    echanges: [["2026-11-30", "Reçu", "Capture recette T-14 – erreur 500", "Julien Fabre"], ["2026-11-27", "Envoyé", "Compte rendu de recette du 27/11", "Moi → Julien Fabre"]] },
  { id: "p3", nom: "Suivi de chantiers", client: "Bâtir Sud", sante: "orange", raison: "Budget consommé à 88 % du prévu (88 j sur 100 j).", ech: ["2026-12-10", "Comité de pilotage"], prevu: 100, conso: 88, raf: 20, maj: "2026-11-27", avenants: "aucun",
    since: "3 mails importés, 2 tâches terminées.", blocage: "Le compte rendu du comité du 24/11 n'est pas validé par le client.", adecider: "Reporter l'écran Planning des équipes à janvier ?", attente: "Validation du compte rendu du comité, demandée le 25/11 (4 jours ouvrés).",
    decisions: ["Écran Planning des équipes déplacé en lot 2 (24/11)."],
    echanges: [["2026-11-30", "Reçu", "RE: Compte rendu comité 24/11", "Marc Teyssier"], ["2026-11-25", "Envoyé", "Compte rendu du comité du 24/11 : merci de valider", "Moi → Marc Teyssier"]] },
  { id: "p4", nom: "Gestion des sinistres", client: "Mutuelle Pyrénées", sante: "orange", raison: "Relance client en retard : validation attendue depuis 6 jours ouvrés.", ech: ["2026-12-11", "Livraison lot 2 – Déclaration"], prevu: 150, conso: 96, raf: 48, maj: "2026-11-27", avenants: "aucun",
    since: "5 mails importés, 3 tâches terminées.", blocage: "La livraison du 11/12 dépend de la validation de la spécification Déclaration.", adecider: "Démarrer le développement avant validation, au risque de reprise ?", attente: "Validation de la spécification Déclaration v1.2, demandée le 23/11 (6 jours ouvrés).",
    decisions: ["Parcours de déclaration en 4 étapes (19/11)."],
    echanges: [["2026-11-23", "Envoyé", "Spécification module Déclaration v1.2 : merci de valider avant le 27/11", "Moi → Sandrine Maury"], ["2026-11-19", "Reçu", "Remarques sur le parcours de déclaration", "Sandrine Maury"]] },
  { id: "p5", nom: "Référentiel produits", client: "Laboratoires Sérac", sante: "orange", raison: "Échéance du 07/12 sous 5 jours ouvrés, avec 3 tâches ouvertes.", ech: ["2026-12-07", "Spécification lot 3"], prevu: 90, conso: 61, raf: 24, maj: "2026-11-27", avenants: "aucun",
    since: "2 mails importés, 1 tâche terminée.", blocage: "Informations de classification manquantes pour 12 produits.", adecider: "Valider le modèle de fiche produit v2 ?", attente: "Informations de classification, demandées le 26/11 (3 jours ouvrés).",
    decisions: ["Modèle de fiche produit v2 retenu (24/11)."],
    echanges: [["2026-11-26", "Envoyé", "Informations de classification des produits : merci de nous les transmettre", "Moi → Inès Combes"], ["2026-11-24", "Reçu", "Modèle de fiche produit v2 – commentaires", "Inès Combes"]] },
  { id: "p6", nom: "Planning ressources", client: "Aéro Composites Tarn", sante: "vert", raison: "Aucune condition d'alerte.", ech: ["2026-12-18", "Atelier de cadrage v2"], prevu: 70, conso: 33, raf: 32, maj: "2026-11-27", avenants: "aucun",
    since: "2 mails importés, 2 tâches terminées.", blocage: "Aucun.", adecider: "Aucune question ouverte.", attente: "Aucune attente client.", decisions: ["Calendrier des équipes importé depuis Excel (25/11)."],
    echanges: [["2026-11-27", "Envoyé", "Point d'avancement du 27/11", "Moi → Thomas Aubry"], ["2026-11-25", "Reçu", "Disponibilités des équipes en décembre", "Thomas Aubry"]] },
  { id: "p7", nom: "Espace clients", client: "Courtage Occitanie", sante: "vert", raison: "Aucune condition d'alerte.", ech: ["2026-12-15", "Démonstration de la recette"], prevu: 110, conso: 52, raf: 50, maj: "2026-11-27", avenants: "aucun",
    since: "3 mails importés, 4 tâches terminées.", blocage: "Aucun.", adecider: "Aucune question ouverte.", attente: "Confirmation des participants à la démonstration, demandée le 27/11 (2 jours ouvrés).", decisions: ["Authentification par e-mail et mot de passe (20/11)."],
    echanges: [["2026-11-30", "Reçu", "Validation du parcours d'inscription", "Léa Pagès"], ["2026-11-27", "Envoyé", "Démonstration du 15/12 : merci de confirmer les participants", "Moi → Léa Pagès"]] },
  { id: "p8", nom: "Gestion documentaire", client: "Cabinet Lavigne", sante: "vert", raison: "Aucune condition d'alerte.", ech: ["2026-12-22", "Livraison de la migration"], prevu: 60, conso: 21, raf: 36, maj: "2026-11-27", avenants: "aucun",
    since: "1 mail importé.", blocage: "Aucun.", adecider: "Aucune question ouverte.", attente: "Aucune attente client.", decisions: ["Arborescence cible validée (18/11)."],
    echanges: [["2026-11-26", "Envoyé", "Fichier de migration : merci de nous transmettre l'export", "Moi → Paul Lavigne"], ["2026-11-18", "Reçu", "Arborescence cible validée", "Paul Lavigne"]] },
];

function budget(s: Source): Budget {
  const projection = s.conso + s.raf;
  const ecart = projection - s.prevu;
  const parts = [0.35, 0.3];
  const lignes = parts.map((x) => ({ prevu: Math.round(s.prevu * x), consomme: Math.round(s.conso * x), resteAFaire: Math.round(s.raf * x) }));
  lignes.push({
    prevu: s.prevu - lignes[0]!.prevu - lignes[1]!.prevu,
    consomme: s.conso - lignes[0]!.consomme - lignes[1]!.consomme,
    resteAFaire: s.raf - lignes[0]!.resteAFaire - lignes[1]!.resteAFaire,
  });
  const libelles = ["Spécifications", "Pilotage et recette", "Livraisons et support"];
  return {
    prevu: s.prevu, consomme: s.conso, resteAFaire: s.raf, projection, ecart,
    ecartPourcent: Math.round((ecart / s.prevu) * 100), pourcentage: Math.round((s.conso / s.prevu) * 100),
    avenants: s.avenants, majLe: s.maj,
    lignes: lignes.map((l, i) => ({ libelle: libelles[i]!, ...l })),
  };
}

const RANG: Record<NiveauSante, number> = { rouge: 0, orange: 1, vert: 2 };

export const PROJETS: ProjetResume[] = SOURCES
  .slice()
  .sort((a, b) => RANG[a.sante] - RANG[b.sante] || a.ech[0].localeCompare(b.ech[0]))
  .map((s) => ({
    id: s.id, nom: s.nom, client: s.client,
    sante: { niveau: s.sante, raison: s.raison, infoBulle: `${HL[s.sante]} : ${s.raison.charAt(0).toLowerCase()}${s.raison.slice(1)}` },
    prochaineEcheance: { date: s.ech[0], libelle: s.ech[1] },
    budget: budget(s),
    depuisLundi: s.since, blocage: s.blocage, aDecider: s.adecider, attente: s.attente, decisions: s.decisions,
    echanges: s.echanges.map(([date, sens, objet, contact]): Echange => ({ date, sens, objet, contact })),
  }));

export const ACTIONS: Action[] = [
  { id: "a1", titre: "Corriger l'erreur 500 à la création de commande (T-14)", projetId: "p2", type: "Test", echeance: "2026-12-02", faite: false },
  { id: "a2", titre: "Relancer le retest de T-09 et T-15, non joués", projetId: "p2", type: "Test", echeance: "2026-12-03", faite: false },
  { id: "a3", titre: "Chiffrer la demande de changement DC-07", projetId: "p1", type: "Tâche", echeance: "2026-12-03", faite: false },
  { id: "a4", titre: "Préparer le point d'avancement hebdomadaire", projetId: "p6", type: "Tâche", echeance: "2026-12-02", faite: false },
  { id: "a5", titre: "Finaliser la spécification du lot 3 (sections 4 à 6)", projetId: "p5", type: "Tâche", echeance: "2026-12-04", faite: false },
  { id: "a6", titre: "Préparer le message de livraison v2.3", projetId: "p2", type: "Livraison", echeance: "2026-12-04", faite: false },
];

export const ECHEANCES: EcheanceProche[] = [
  { date: "2026-12-02", libelle: "Point d'avancement hebdomadaire", projetId: "p6", precision: "" },
  { date: "2026-12-04", libelle: "Livraison v2.3", projetId: "p2", precision: "14 tests sur 18" },
  { date: "2026-12-04", libelle: "Remise du chiffrage DC-07", projetId: "p1", precision: "" },
  { date: "2026-12-07", libelle: "Spécification lot 3", projetId: "p5", precision: "3 tâches ouvertes" },
];

export const JALONS: Jalon[] = (
  [
    ["p2", "2026-12-04", "Livraison v2.3", "livraison"], ["p2", "2026-12-14", "Recette de non-régression", "jalon"],
    ["p1", "2026-12-04", "Remise du chiffrage DC-07", "jalon"], ["p1", "2026-12-11", "Fin de recette – Facturation", "livraison"], ["p1", "2027-01-08", "Livraison Facturation", "livraison"],
    ["p5", "2026-12-07", "Spécification lot 3", "jalon"], ["p5", "2026-12-21", "Livraison lot 3", "livraison"],
    ["p3", "2026-12-10", "Comité de pilotage", "jalon"], ["p3", "2027-01-07", "Livraison lot 1", "livraison"],
    ["p4", "2026-12-11", "Livraison lot 2 – Déclaration", "livraison"], ["p4", "2027-01-06", "Recette lot 2", "jalon"],
    ["p7", "2026-12-15", "Démonstration de la recette", "jalon"], ["p7", "2027-01-05", "Livraison v1", "livraison"],
    ["p6", "2026-12-18", "Atelier de cadrage v2", "jalon"], ["p8", "2026-12-22", "Livraison de la migration", "livraison"],
  ] as const
).map(([projetId, date, libelle, type]) => ({ projetId, date, libelle, type }));

const NIVEAUX = ["Rappel courtois", "Relance ferme", "Escalade vers un responsable"] as const;
const jm = (iso: string) => `${iso.slice(8, 10)}/${iso.slice(5, 7)}`;

function brouillon(prenom: string, objet: string, attendu: string, envoye: string, butoir: string, echeance: string, nb: number): string {
  if (nb === 0) return `Bonjour ${prenom},\n\nJe me permets de revenir vers vous au sujet de « ${objet} » envoyé le ${jm(envoye)}. Pourriez-vous nous transmettre ${attendu} avant le ${jm(butoir)} ?\n\nMerci d'avance et bonne journée,\n${SIGNATURE}`;
  if (nb === 1) return `Bonjour ${prenom},\n\nSans retour de votre part depuis le ${jm(envoye)}, je me permets de relancer : ${attendu} est nécessaire pour tenir l'échéance du ${echeance}. Pourriez-vous nous la communiquer avant le ${jm(butoir)} ?\n\nBien cordialement,\n${SIGNATURE}`;
  return `Bonjour ${prenom},\n\nNous n'avons pas reçu ${attendu} malgré nos précédents messages. Pourriez-vous en parler à votre responsable avant le ${jm(butoir)} ?\n\nBien cordialement,\n${SIGNATURE}`;
}

const R = [
  { id: "r1", projetId: "p4", contact: "Sandrine Maury", prenom: "Sandrine", envoyeLe: "2026-11-23", jours: 6, objet: "Spécification module Déclaration v1.2", attendu: "la validation de la spécification", butoir: "2026-12-03", nb: 1, raison: "Livraison du 11/12 dépend de cette validation, sans réponse depuis 6 jours ouvrés.", sc: [36, 25, 10, 12], ech: "11/12" },
  { id: "r2", projetId: "p1", contact: "Hélène Brun", prenom: "Hélène", envoyeLe: "2026-11-24", jours: 5, objet: "Demande de changement DC-07", attendu: "votre décision sur la demande de changement DC-07", butoir: "2026-12-03", nb: 0, raison: "La fin de recette du 11/12 dépend de la décision sur DC-07, sans réponse depuis 5 jours ouvrés.", sc: [30, 21, 20, 9], ech: "11/12" },
  { id: "r3", projetId: "p3", contact: "Marc Teyssier", prenom: "Marc", envoyeLe: "2026-11-25", jours: 4, objet: "Compte rendu du comité du 24/11", attendu: "la validation du compte rendu", butoir: "2026-12-04", nb: 0, raison: "Comité du 10/12 : compte rendu du 24/11 non validé, sans réponse depuis 4 jours ouvrés.", sc: [26, 17, 10, 9], ech: "10/12" },
  { id: "r4", projetId: "p5", contact: "Inès Combes", prenom: "Inès", envoyeLe: "2026-11-26", jours: 3, objet: "Informations de classification des produits", attendu: "les informations de classification des produits", butoir: "2026-12-03", nb: 0, raison: "Spécification du 07/12 : classification attendue, sans réponse depuis 3 jours ouvrés.", sc: [32, 13, 10, 6], ech: "07/12" },
  { id: "r5", projetId: "p7", contact: "Léa Pagès", prenom: "Léa", envoyeLe: "2026-11-27", jours: 2, objet: "Démonstration du 15/12", attendu: "la liste des participants à la démonstration", butoir: "2026-12-04", nb: 0, raison: "Démonstration du 15/12 : participants à confirmer, sans réponse depuis 2 jours ouvrés.", sc: [18, 6, 0, 12], ech: "15/12" },
];

export const RELANCES: Relance[] = R.map((r) => ({
  id: r.id, projetId: r.projetId, contact: r.contact, raison: r.raison, envoyeLe: r.envoyeLe, joursAttente: r.jours,
  niveau: NIVEAUX[Math.min(r.nb, 2)]!, relancesFaites: r.nb,
  score: { echeance: r.sc[0]!, anciennete: r.sc[1]!, sante: r.sc[2]!, client: r.sc[3]! },
  brouillon: brouillon(r.prenom, r.objet, r.attendu, r.envoyeLe, r.butoir, r.ech, r.nb),
  butoir: r.butoir,
}));

export const JOURS_OUVRES_A_VENIR = ["2026-12-01", "2026-12-02", "2026-12-03", "2026-12-04", "2026-12-07", "2026-12-08"];
export const FERIES = [{ date: "2026-12-25", libelle: "Noël" }, { date: "2027-01-01", libelle: "Jour de l'an" }];
export const DEBUT_FRISE = "2026-11-30";

/** Boîte d'entrée de démonstration : éléments de la maquette, alignés sur ce que produit le moteur en phase 1. */
export interface ElementDemo {
  element: import("../pont/contrat").ElementBoite;
  /** Correspondant, pour montrer la règle apprise lors d'une correction de projet. */
  adresse: string | null;
}

export const BOITE: ElementDemo[] = [
  { adresse: "marc.teyssier@bati-sud.example", element: { id: "i1", type: "Mail reçu", titre: "RE: Compte rendu comité 24/11", de: "Marc Teyssier · bati-sud.example", date: "2026-11-30",
    extrait: "« Bonjour, quelques corrections sur le point 3, sinon c'est validé de mon côté. »", projetPropose: "p3",
    raison: "Même fil qu'un échange déjà classé dans « Suivi de chantiers ».",
    actions: [{ libelle: "Clôturer l'attente « Validation du compte rendu du comité »" }, { libelle: "Créer la tâche « Corriger le point 3 du compte rendu » pour le 03/12" }],
    estEnvoye: false, attenteProposee: false, indiceAttente: "" } },
  { adresse: "ines.combes@laboratoires-serac.example", element: { id: "i2", type: "Mail envoyé", titre: "Demande de validation du lot 3", de: "À Inès Combes · laboratoires-serac.example", date: "2026-11-30",
    extrait: "« … merci de confirmer avant le 07/12 la liste des produits du lot 3. »", projetPropose: "p5",
    raison: "Destinataire du domaine laboratoires-serac.example, client de « Référentiel produits ».",
    actions: [{ libelle: "Ouvrir une attente de réponse, à relancer après 3 jours ouvrés (03/12)" }],
    estEnvoye: true, attenteProposee: true, indiceAttente: "une demande a été détectée" } },
  { adresse: "thomas.aubry@aero-composites.example", element: { id: "i3", type: "Mail envoyé", titre: "Compte rendu de l'atelier du 30/11", de: "À Thomas Aubry · aero-composites.example", date: "2026-11-30",
    extrait: "« Veuillez trouver ci-joint le compte rendu de l'atelier. »", projetPropose: "p6",
    raison: "Destinataire du domaine aero-composites.example, client de « Planning ressources ».",
    actions: [{ libelle: "Rattacher au projet et archiver les pièces jointes" }],
    estEnvoye: true, attenteProposee: false, indiceAttente: "aucune question détectée" } },
  { adresse: null, element: { id: "i4", type: "Capture", titre: "Capture_2026-11-30_recette.png", de: "Image déposée ou collée", date: "2026-11-30",
    extrait: "Texte repéré par OCR : « Test T-14 – Création de commande – Erreur 500 »", projetPropose: "p2",
    raison: "Mot-clé « T-14 » associé à « Gestion des commandes ».",
    actions: [{ libelle: "Rattacher la capture au projet" }],
    estEnvoye: false, attenteProposee: false, indiceAttente: "" } },
  { adresse: null, element: { id: "i5", type: "Tableur", titre: "budget-decembre.csv", de: "Fichier CSV · 3 lignes", date: "2026-12-01",
    extrait: "3 lignes budgétaires repérées (colonnes : Ligne budgétaire, Prévu (j), Consommé, Reste à faire).", projetPropose: null,
    raison: "Aucun projet reconnu : choisir le projet dans la liste.",
    actions: [{ libelle: "Mettre à jour 3 lignes budgétaires" }],
    estEnvoye: false, attenteProposee: false, indiceAttente: "" } },
  { adresse: "helene.brun@cordier-logistique.example", element: { id: "i6", type: "Mail reçu", titre: "TR: Demande de changement DC-07 – impact budget", de: "Hélène Brun · cordier-logistique.example", date: "2026-11-30",
    extrait: "« Nous souhaitons ajouter la gestion des acomptes ; pouvez-vous chiffrer ? »", projetPropose: "p1",
    raison: "Expéditeur du domaine cordier-logistique.example, client de « Portail Fournisseurs ».",
    actions: [{ libelle: "Créer la tâche « Traiter : Nous souhaitons ajouter la gestion des acomptes ; pouvez-vous chiffrer ? »" }],
    estEnvoye: false, attenteProposee: false, indiceAttente: "" } },
];

/** Clients de démonstration (domaines fictifs en .example). */
export const CLIENTS = [
  { id: "c1", nom: "Cordier Logistique", domaines: ["cordier-logistique.example"], poids: 4, delaiRelance: 3 },
  { id: "c2", nom: "Maison Verdier", domaines: ["maison-verdier.example"], poids: 3, delaiRelance: 3 },
  { id: "c3", nom: "Bâtir Sud", domaines: ["bati-sud.example"], poids: 3, delaiRelance: 3 },
  { id: "c4", nom: "Mutuelle Pyrénées", domaines: ["mutuelle-pyrenees.example"], poids: 4, delaiRelance: 3 },
  { id: "c5", nom: "Laboratoires Sérac", domaines: ["laboratoires-serac.example"], poids: 2, delaiRelance: 3 },
  { id: "c6", nom: "Aéro Composites Tarn", domaines: ["aero-composites.example"], poids: 3, delaiRelance: 5 },
  { id: "c7", nom: "Courtage Occitanie", domaines: ["courtage-occitanie.example"], poids: 4, delaiRelance: 3 },
  { id: "c8", nom: "Cabinet Lavigne", domaines: ["cabinet-lavigne.example"], poids: 2, delaiRelance: 3 },
];
