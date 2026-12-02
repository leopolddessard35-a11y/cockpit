/**
 * Jeu de démonstration : les 8 clients AidPortfolio de l'utilisateur (ACF, FHW, IECD, GARDP, Windler, FAGI,
 * Agronutrition, RSF), avec un quotidien d'éditeur plausible : tickets de support, lots d'évolutions,
 * paramétrage, reprise de données, recette, mise en production, COPIL.
 * Tout est FICTIF : chiffres, tickets, échanges. Les interlocuteurs sont désignés par leur rôle et les
 * domaines de messagerie en .example, pour ne pas fabriquer de vraies adresses.
 * Ces valeurs simulent ce que le domaine C# calculera dans l'application (santé, ordre, budgets).
 */
import type { Action, Budget, EcheanceProche, ElementBoite, Echange, EtapeLot, Jalon, ModeProjet, NiveauSante, ProjetResume, Relance } from "../pont/contrat";

export const AUJOURDHUI = "2026-12-01";
export const SIGNATURE = "Léopold";

const HL: Record<NiveauSante, string> = { rouge: "Rouge", orange: "Orange", vert: "Vert" };

interface LigneSource { libelle: string; prevu: number; consomme: number; resteAFaire: number; module: string | null; etape?: EtapeLot; etiquette?: string; ticketsOuverts?: number }
interface Source {
  id: string; nom: string; client: string; mode: ModeProjet; modules: string[]; sante: NiveauSante; raison: string;
  ech: [string, string]; budgetInitial: number; lignes: LigneSource[]; maj: string; avenants: string;
  since: string; blocage: string; adecider: string; attente: string; decisions: string[];
  echanges: [string, "Reçu" | "Envoyé", string, string][];
}

const SOURCES: Source[] = [
  { id: "p1", nom: "ACF", client: "Action contre la Faim", mode: "run", modules: ["AMS", "PIFI"], sante: "rouge",
    raison: "Tâche prioritaire en retard : « Ticket 4512 – Export des engagements PIFI en erreur », prévue le 27/11.",
    ech: ["2026-12-08", "Recette du lot d'évolutions AMS 2026-2"], budgetInitial: 0,
    lignes: [
      { libelle: "Lot d'évolutions AMS 2026-2", prevu: 25, consomme: 19, resteAFaire: 6, module: "AMS" },
      { libelle: "Lot d'évolutions PIFI 2026-2", prevu: 18, consomme: 11, resteAFaire: 5, module: "PIFI" },
    ], maj: "2026-11-27", avenants: "aucun",
    since: "5 échanges importés, 6 tickets traités.", blocage: "Ticket 4512 : l'export des engagements PIFI échoue pour les conventions multi-bailleurs.",
    adecider: "Inclure le tableau de bord bailleurs dans le lot AMS 2026-2 ou le reporter en 2027 ?",
    attente: "Validation des spécifications du tableau de bord bailleurs, demandée le 24/11 (5 jours ouvrés).",
    decisions: ["Gel du périmètre du lot PIFI 2026-2 jusqu'à la correction du ticket 4512 (26/11)."],
    echanges: [["2026-11-30", "Reçu", "TR: Export des engagements PIFI – message d'erreur", "Contrôle de gestion siège"], ["2026-11-24", "Envoyé", "Spécifications du tableau de bord bailleurs : merci de valider", "Moi → Référente AMS"], ["2026-11-20", "Reçu", "Retour sur la maquette du suivi des opportunités", "Référente AMS"]] },
  { id: "p2", nom: "GARDP", client: "Global Antibiotic Research and Development Partnership", mode: "build", modules: [], sante: "orange",
    raison: "Relance client en retard : fichier de reprise des contrats attendu depuis 4 jours ouvrés.",
    ech: ["2026-12-04", "Livraison de la reprise des contrats (lot 2)"], budgetInitial: 70,
    lignes: [
      { libelle: "Paramétrage AMS", prevu: 30, consomme: 32, resteAFaire: 2, module: null },
      { libelle: "Reprise de données", prevu: 20, consomme: 24, resteAFaire: 4, module: null },
      { libelle: "Formation et accompagnement", prevu: 20, consomme: 17, resteAFaire: 3, module: null },
    ], maj: "2026-11-27", avenants: "aucun",
    since: "4 échanges importés, 3 tâches terminées.", blocage: "Le fichier de reprise des contrats (lot 2) n'est pas encore transmis.",
    adecider: "Faire signer le devis de 8 j pour la reprise complémentaire, ou réduire le périmètre repris ?",
    attente: "Fichier de reprise des contrats, demandé le 25/11 (4 jours ouvrés).",
    decisions: ["Reprise limitée aux contrats actifs depuis 2022 (19/11)."],
    echanges: [["2026-11-30", "Reçu", "RE: Calendrier de mise en production AMS", "Chef de projet SI"], ["2026-11-25", "Envoyé", "Fichier de reprise des contrats – lot 2 : merci de nous le transmettre", "Moi → Chef de projet SI"]] },
  { id: "p3", nom: "IECD", client: "Institut Européen de Coopération et de Développement", mode: "run", modules: [], sante: "orange",
    raison: "Budget consommé à 88 % du prévu (35 j sur 40 j).",
    ech: ["2026-12-11", "Remise du chiffrage des évolutions 2027"], budgetInitial: 0,
    lignes: [{ libelle: "Lot d'évolutions 2026", prevu: 40, consomme: 35, resteAFaire: 6, module: null }], maj: "2026-11-27", avenants: "1 non signé",
    since: "3 échanges importés, 2 tickets traités.", blocage: "Aucun.", adecider: "Proposer un lot d'évolutions 2027 dédié au suivi des formations ?",
    attente: "Liste des besoins 2027, demandée le 26/11 (3 jours ouvrés).", decisions: ["Formation PIFI des équipes pays faite à distance (30/11)."],
    echanges: [["2026-11-30", "Envoyé", "Compte rendu de la formation PIFI", "Moi → Contrôleur de gestion"], ["2026-11-26", "Envoyé", "Évolutions 2027 : merci de nous transmettre vos besoins", "Moi → Contrôleur de gestion"]] },
  { id: "p4", nom: "FHW", client: "Fondation Hans Wilsdorf", mode: "build", modules: [], sante: "orange",
    raison: "Relance client en retard : validation du cahier de paramétrage attendue depuis 6 jours ouvrés.",
    ech: ["2026-12-11", "Fin du paramétrage AidPortfolio"], budgetInitial: 45,
    lignes: [{ libelle: "Paramétrage", prevu: 25, consomme: 12, resteAFaire: 13, module: null }, { libelle: "Formation", prevu: 10, consomme: 0, resteAFaire: 10, module: null }],
    maj: "2026-11-27", avenants: "aucun",
    since: "2 échanges importés, 1 tâche terminée.", blocage: "Le paramétrage du 11/12 dépend de la validation du cahier de paramétrage.",
    adecider: "Démarrer le paramétrage des workflows avant validation, au risque de reprise ?",
    attente: "Validation du cahier de paramétrage v1.1, demandée le 23/11 (6 jours ouvrés).", decisions: ["Atelier workflows de validation tenu le 19/11."],
    echanges: [["2026-11-23", "Envoyé", "Cahier de paramétrage AidPortfolio v1.1 : merci de valider avant le 27/11", "Moi → Responsable financements"], ["2026-11-19", "Reçu", "Remarques sur les workflows de validation", "Responsable financements"]] },
  { id: "p5", nom: "Windler", client: "Jakob und Emma Windler-Stiftung", mode: "run", modules: [], sante: "orange",
    raison: "Échéance du 07/12 sous 5 jours ouvrés, avec 3 tâches ouvertes.",
    ech: ["2026-12-07", "MEP du correctif « édition des conventions »"], budgetInitial: 0,
    lignes: [{ libelle: "Lot d'évolutions 2026", prevu: 15, consomme: 8, resteAFaire: 5, module: null }], maj: "2026-11-27", avenants: "aucun",
    since: "2 échanges importés, 1 ticket traité.", blocage: "Aucun.", adecider: "Aucune question ouverte.",
    attente: "Signature du PV de recette, demandée le 27/11 (2 jours ouvrés).", decisions: ["Correctif livré en recette le 30/11."],
    echanges: [["2026-11-30", "Reçu", "Recette du correctif : validé", "Administratrice"], ["2026-11-27", "Envoyé", "PV de recette du correctif : merci de le signer avant la MEP du 07/12", "Moi → Administratrice"]] },
  { id: "p6", nom: "Agronutrition", client: "Agronutrition", mode: "build", modules: [], sante: "vert", raison: "Aucune condition d'alerte.",
    ech: ["2026-12-16", "Atelier de cadrage du suivi des essais"], budgetInitial: 30,
    lignes: [{ libelle: "Cadrage et maquettes", prevu: 10, consomme: 4, resteAFaire: 6, module: null }], maj: "2026-11-27", avenants: "aucun",
    since: "1 échange importé.", blocage: "Aucun.", adecider: "Aucune question ouverte.", attente: "Aucune attente client.",
    decisions: ["Maquettes du suivi des essais présentées le 25/11."],
    echanges: [["2026-11-25", "Envoyé", "Maquettes du suivi des essais", "Moi → Direction R&D"]] },
  { id: "p7", nom: "RSF", client: "Reporters sans frontières", mode: "run", modules: [], sante: "orange", raison: "Budget consommé à 90 % du prévu (27 j sur 30 j).",
    ech: ["2026-12-15", "COPIL semestriel"], budgetInitial: 0,
    lignes: [{ libelle: "Lot d'évolutions 2026", prevu: 30, consomme: 27, resteAFaire: 6, module: null }, { libelle: "Lot d'évolutions 2027-1", prevu: 9, consomme: 0, resteAFaire: 9, module: null, etape: "validation", etiquette: "RSF_2027-1", ticketsOuverts: 5 }], maj: "2026-11-27", avenants: "aucun",
    since: "2 échanges importés, 3 tickets traités.", blocage: "Aucun.", adecider: "Aucune question ouverte.", attente: "Estimation du lot 2027-1 transmise le 27/11, en attente de validation (2 jours ouvrés).",
    decisions: ["Accès des partenaires en lecture seule validé (20/11)."],
    echanges: [["2026-11-30", "Reçu", "Ticket 3381 – droits de lecture des partenaires", "Responsable administratif"], ["2026-11-24", "Envoyé", "Ordre du jour du COPIL semestriel", "Moi → Responsable administratif"]] },
  { id: "p8", nom: "FAGI", client: "FAGI", mode: "run", modules: [], sante: "vert", raison: "Aucune condition d'alerte.",
    ech: ["2026-12-18", "MEP du lot d'évolutions 2026-2"], budgetInitial: 0,
    lignes: [{ libelle: "Lot d'évolutions 2026", prevu: 14, consomme: 6, resteAFaire: 5, module: null }], maj: "2026-11-27", avenants: "aucun",
    since: "2 tickets livrés en preprod.", blocage: "Aucun.", adecider: "Aucune question ouverte.",
    attente: "Validation de 2 tickets livrés en preprod, depuis le 30/11 (2 jours ouvrés).",
    decisions: ["Recette des deux évolutions confiée à l'équipe du client (30/11)."],
    echanges: [["2026-11-30", "Envoyé", "Livraison en preprod : merci de valider les deux évolutions", "Moi → Référent métier"]] },
];

function budget(s: Source): Budget {
  // Seuls les lots dont le devis est signé comptent dans l'enveloppe.
  const signees = s.lignes.filter((l) => (l.etape ?? "signe") === "signe");
  const prevu = s.budgetInitial || signees.reduce((t, l) => t + l.prevu, 0);
  const consomme = signees.reduce((t, l) => t + l.consomme, 0);
  const resteAFaire = signees.reduce((t, l) => t + l.resteAFaire, 0);
  const projection = consomme + resteAFaire;
  const ecart = projection - prevu;
  return {
    prevu, consomme, resteAFaire, projection, ecart,
    ecartPourcent: Math.round((ecart / prevu) * 100), pourcentage: Math.round((consomme / prevu) * 100),
    avenants: s.avenants, majLe: s.maj,
    lignes: signees.map(({ libelle, prevu: p, consomme: c, resteAFaire: r }) => ({ libelle, prevu: p, consomme: c, resteAFaire: r })),
  };
}

const RANG: Record<NiveauSante, number> = { rouge: 0, orange: 1, vert: 2 };

/** Lignes budgétaires de démonstration avec leur module (lot d'évolutions par module). */
export const LIGNES = SOURCES.flatMap((s) => s.lignes.map((l, i) => ({ id: `${s.id}-l${i + 1}`, projetId: s.id, majLe: s.maj, ...l, etape: l.etape ?? ("signe" as EtapeLot), etiquette: l.etiquette ?? null, ticketsOuverts: l.ticketsOuverts ?? 0 })));

export const PROJETS: ProjetResume[] = SOURCES
  .slice()
  .sort((a, b) => RANG[a.sante] - RANG[b.sante] || a.ech[0].localeCompare(b.ech[0]))
  .map((s) => ({
    id: s.id, nom: s.nom, client: s.client, mode: s.mode, modules: s.modules,
    sante: { niveau: s.sante, raison: s.raison, infoBulle: `${HL[s.sante]} : ${s.raison.charAt(0).toLowerCase()}${s.raison.slice(1)}` },
    prochaineEcheance: { date: s.ech[0], libelle: s.ech[1] },
    budget: budget(s), suiviEnveloppe: s.mode !== "build",
    depuisLundi: s.since, blocage: s.blocage, aDecider: s.adecider, attente: s.attente, decisions: s.decisions,
    echanges: s.echanges.map(([date, sens, objet, contact]): Echange => ({ date, sens, objet, contact, nature: "", tickets: [] })),
  }));

export const BUDGETS_INITIAUX: Record<string, number> = Object.fromEntries(SOURCES.map((s) => [s.id, s.budgetInitial]));

/** Tâches de démonstration (tickets de support compris) : module et référence de ticket éventuels. */
export const ACTIONS: (Action & { module: string | null; reference: string | null; prioritaire: boolean })[] = [
  { id: "a1", titre: "Corriger l'export des engagements PIFI en erreur", reference: "4512", projetId: "p1", module: "PIFI", type: "Tâche", echeance: "2026-11-27", faite: false, prioritaire: true },
  { id: "a2", titre: "Contrôler le fichier de reprise des contrats (lot 2)", reference: null, projetId: "p2", module: null, type: "Tâche", echeance: "2026-12-03", faite: false, prioritaire: false },
  { id: "a3", titre: "Préparer le support du COPIL trimestriel", reference: null, projetId: "p1", module: null, type: "Tâche", echeance: "2026-12-08", faite: false, prioritaire: false },
  { id: "a4", titre: "Préparer la MEP du correctif « édition des conventions »", reference: null, projetId: "p5", module: null, type: "Livraison", echeance: "2026-12-04", faite: false, prioritaire: false },
  { id: "a5", titre: "Chiffrer le lot d'évolutions 2027 (suivi des formations)", reference: null, projetId: "p3", module: null, type: "Tâche", echeance: "2026-12-04", faite: false, prioritaire: false },
  { id: "a6", titre: "Relancer la validation du cahier de paramétrage", reference: null, projetId: "p4", module: null, type: "Tâche", echeance: "2026-12-01", faite: false, prioritaire: false },
  { id: "a7", titre: "Donner les droits de lecture aux partenaires", reference: "3381", projetId: "p7", module: null, type: "Tâche", echeance: "2026-12-03", faite: false, prioritaire: false },
];

export const ECHEANCES: EcheanceProche[] = [
  { date: "2026-12-04", libelle: "Livraison de la reprise des contrats (lot 2)", projetId: "p2", precision: "1 tâche ouverte" },
  { date: "2026-12-07", libelle: "MEP du correctif « édition des conventions »", projetId: "p5", precision: "3 tâches ouvertes" },
  { date: "2026-12-08", libelle: "Recette du lot d'évolutions AMS 2026-2", projetId: "p1", precision: "AMS" },
];

/** Jalons de démonstration (COPIL, recettes, mises en production), avec leur module. */
export const JALONS: (Jalon & { module: string | null })[] = (
  [
    ["p1", "2026-12-08", "Recette du lot d'évolutions AMS 2026-2", "jalon", "AMS"], ["p1", "2026-12-09", "PV de recette AMS 2026-2", "jalon", "AMS"],
    ["p1", "2026-12-10", "COPIL trimestriel", "jalon", null], ["p1", "2026-12-17", "MEP PIFI – lot 2026-2", "livraison", "PIFI"],
    ["p2", "2026-12-04", "Livraison de la reprise des contrats (lot 2)", "livraison", null], ["p2", "2026-12-15", "Formation des administrateurs", "jalon", null],
    ["p2", "2027-01-11", "MEP AMS", "livraison", null],
    ["p3", "2026-12-11", "Remise du chiffrage des évolutions 2027", "jalon", null],
    ["p4", "2026-12-11", "Fin du paramétrage AidPortfolio", "jalon", null], ["p4", "2027-01-08", "Recette utilisateurs", "jalon", null],
    ["p5", "2026-12-07", "MEP du correctif « édition des conventions »", "livraison", null], ["p5", "2026-12-04", "PV de recette du correctif", "jalon", null],
    ["p6", "2026-12-16", "Atelier de cadrage du suivi des essais", "jalon", null],
    ["p7", "2026-12-15", "COPIL semestriel", "jalon", null], ["p7", "2027-01-05", "MEP 2027-1", "livraison", null],
    ["p7", "2026-11-20", "MEP 2026-3", "livraison", null], ["p1", "2026-11-26", "Livraison en recette du lot AMS 2026-1", "jalon", "AMS"],
  ] as const
).map(([projetId, date, libelle, type, module]) => ({ projetId, date, libelle, type, module }));

const NIVEAUX = ["Rappel courtois", "Relance ferme", "Escalade vers un responsable"] as const;
const jm = (iso: string) => `${iso.slice(8, 10)}/${iso.slice(5, 7)}`;

function brouillon(objet: string, attendu: string, envoye: string, butoir: string, echeance: string, nb: number): string {
  if (nb === 0) return `Bonjour,\n\nJe me permets de revenir vers vous au sujet de « ${objet} » envoyé le ${jm(envoye)}. Pourriez-vous nous transmettre ${attendu} avant le ${jm(butoir)} ?\n\nMerci d'avance et bonne journée,\n${SIGNATURE}`;
  if (nb === 1) return `Bonjour,\n\nSans retour de votre part depuis le ${jm(envoye)}, je me permets de relancer : ${attendu} est nécessaire pour tenir l'échéance du ${echeance}. Pourriez-vous nous la communiquer avant le ${jm(butoir)} ?\n\nBien cordialement,\n${SIGNATURE}`;
  return `Bonjour,\n\nNous n'avons pas reçu ${attendu} malgré nos précédents messages. Pourriez-vous en parler à votre responsable avant le ${jm(butoir)} ?\n\nBien cordialement,\n${SIGNATURE}`;
}

const R = [
  { id: "r1", projetId: "p4", contact: "Responsable financements", envoyeLe: "2026-11-23", jours: 6, objet: "Cahier de paramétrage AidPortfolio v1.1", attendu: "la validation du cahier de paramétrage", butoir: "2026-12-03", nb: 1, raison: "Le paramétrage du 11/12 dépend de cette validation, sans réponse depuis 6 jours ouvrés.", sc: [36, 25, 10, 9], ech: "11/12" },
  { id: "r2", projetId: "p1", contact: "Référente AMS", envoyeLe: "2026-11-24", jours: 5, objet: "Spécifications du tableau de bord bailleurs", attendu: "votre validation des spécifications", butoir: "2026-12-03", nb: 0, raison: "La recette AMS du 08/12 dépend de cette validation, sans réponse depuis 5 jours ouvrés.", sc: [32, 21, 20, 15], ech: "08/12" },
  { id: "r3", projetId: "p2", contact: "Chef de projet SI", envoyeLe: "2026-11-25", jours: 4, objet: "Fichier de reprise des contrats – lot 2", attendu: "le fichier de reprise des contrats", butoir: "2026-12-03", nb: 0, raison: "Reprise du 04/12 : fichier des contrats attendu, sans réponse depuis 4 jours ouvrés.", sc: [38, 17, 20, 12], ech: "04/12" },
  { id: "r4", projetId: "p3", contact: "Contrôleur de gestion", envoyeLe: "2026-11-26", jours: 3, objet: "Évolutions 2027", attendu: "la liste de vos besoins 2027", butoir: "2026-12-04", nb: 0, raison: "Chiffrage du 11/12 : besoins 2027 attendus, sans réponse depuis 3 jours ouvrés.", sc: [20, 13, 10, 9], ech: "11/12" },
  { id: "r5", projetId: "p5", contact: "Administratrice", envoyeLe: "2026-11-27", jours: 2, objet: "PV de recette du correctif", attendu: "la signature du PV de recette", butoir: "2026-12-03", nb: 0, raison: "MEP du 07/12 : PV de recette à signer, sans réponse depuis 2 jours ouvrés.", sc: [30, 6, 10, 6], ech: "07/12" },
];

export const RELANCES: Relance[] = R.map((r) => ({
  id: r.id, projetId: r.projetId, contact: r.contact, raison: r.raison, envoyeLe: r.envoyeLe, joursAttente: r.jours,
  niveau: NIVEAUX[Math.min(r.nb, 2)]!, relancesFaites: r.nb,
  score: { echeance: r.sc[0]!, anciennete: r.sc[1]!, sante: r.sc[2]!, client: r.sc[3]! },
  brouillon: brouillon(r.objet, r.attendu, r.envoyeLe, r.butoir, r.ech, r.nb),
  butoir: r.butoir,
})).sort((a, b) => {
  const t = (x: Relance) => x.score.echeance + x.score.anciennete + x.score.sante + x.score.client;
  return t(b) - t(a);
});

export const JOURS_OUVRES_A_VENIR = ["2026-12-01", "2026-12-02", "2026-12-03", "2026-12-04", "2026-12-07", "2026-12-08"];
export const FERIES = [{ date: "2026-12-25", libelle: "Noël" }, { date: "2027-01-01", libelle: "Jour de l'an" }];
export const DEBUT_FRISE = "2026-11-30";

/** Boîte d'entrée de démonstration, alignée sur ce que produit le moteur en phase 1. */
export interface ElementDemo {
  element: ElementBoite;
  /** Correspondant, pour montrer la règle apprise lors d'une correction de projet. */
  adresse: string | null;
}

export const BOITE: ElementDemo[] = [
  { adresse: "referente.ams@acf.example", element: { id: "i1", type: "Mail reçu", titre: "RE: Spécifications du tableau de bord bailleurs", de: "Référente AMS · acf.example", date: "2026-11-30",
    extrait: "« Bonjour, deux remarques sur les filtres par bailleur, sinon c'est validé de notre côté. »", projetPropose: "p1",
    raison: "Même fil qu'un échange déjà classé dans « ACF ».",
    actions: [{ libelle: "Clôturer l'attente « Validation des spécifications du tableau de bord bailleurs »" }, { libelle: "Créer la tâche « Intégrer les remarques sur les filtres par bailleur » pour le 04/12" }],
    estEnvoye: false, attenteProposee: false, indiceAttente: "", nature: "Réponse", tickets: [] } },
  { adresse: "chef.projet.si@gardp.example", element: { id: "i2", type: "Mail envoyé", titre: "Fichier de reprise des contrats – lot 2", de: "À Chef de projet SI · gardp.example", date: "2026-11-30",
    extrait: "« … merci de nous transmettre avant le 03/12 le fichier des contrats actifs depuis 2022. »", projetPropose: "p2",
    raison: "Destinataire du domaine gardp.example, client de « GARDP ».",
    actions: [{ libelle: "Ouvrir une attente de réponse, à relancer après 3 jours ouvrés (03/12)" }],
    estEnvoye: true, attenteProposee: true, indiceAttente: "une demande a été détectée", nature: "Demande", tickets: [] } },
  { adresse: "controle.gestion@iecd.example", element: { id: "i3", type: "Mail envoyé", titre: "Compte rendu de la formation PIFI", de: "À Contrôleur de gestion · iecd.example", date: "2026-11-30",
    extrait: "« Veuillez trouver ci-joint le compte rendu de la formation PIFI et le support présenté. »", projetPropose: "p3",
    raison: "Destinataire du domaine iecd.example, client de « IECD ».",
    actions: [{ libelle: "Rattacher au projet et archiver les pièces jointes" }],
    estEnvoye: true, attenteProposee: false, indiceAttente: "aucune question détectée", nature: "Information", tickets: [] } },
  { adresse: null, element: { id: "i4", type: "Capture", titre: "Capture_2026-11-30_PIFI_export.png", de: "Image déposée ou collée", date: "2026-11-30",
    extrait: "Texte repéré par OCR : « Erreur lors de l'export des engagements – convention multi-bailleurs »", projetPropose: "p1",
    raison: "Mot-clé « PIFI » associé à « ACF ».",
    actions: [{ libelle: "Rattacher la capture au projet" }],
    estEnvoye: false, attenteProposee: false, indiceAttente: "", nature: "Information", tickets: [] } },
  { adresse: null, element: { id: "i5", type: "Tableur", titre: "export-jira-30-11.csv", de: "Fichier CSV · 14 lignes", date: "2026-12-01",
    extrait: "14 tickets repérés, dont 7 à faire et 2 en attente du client (colonnes : Clé de ticket, Résumé, Statut, Priorité, Composants).", projetPropose: null,
    raison: "Aucun projet reconnu : choisir le projet dans la liste.",
    actions: [{ libelle: "Créer ou mettre à jour les tâches des tickets (les tickets fermés et inconnus sont ignorés)" }],
    estEnvoye: false, attenteProposee: false, indiceAttente: "", nature: "Information", tickets: [] } },
  { adresse: "responsable.programmes@iecd.example", element: { id: "i6", type: "Mail reçu", titre: "[IECD] Demande d'évolution : suivi des formations en ligne", de: "Responsable programmes · iecd.example", date: "2026-11-30",
    extrait: "« Nous aimerions suivre les sessions de formation en ligne dans AidPortfolio ; pouvez-vous nous transmettre un chiffrage avant le 11/12 ? »", projetPropose: "p3",
    raison: "Objet : [IECD] désigne « IECD ».",
    actions: [{ libelle: "Créer la tâche « Traiter : pouvez-vous nous transmettre un chiffrage avant le 11/12 ? » pour le 11/12" }],
    estEnvoye: false, attenteProposee: false, indiceAttente: "", nature: "Demande", tickets: [] } },
  { adresse: "referente.ams@acf.example", element: { id: "i7", type: "Mail reçu", titre: "RE: [ACF] Planning de la recette de décembre", de: "Référente AMS · acf.example", date: "2026-11-27",
    extrait: "« Bonjour, voici les disponibilités de l'équipe pour la recette de décembre. »", projetPropose: "p1",
    raison: "Objet : [ACF] désigne « ACF ».",
    actions: [{ libelle: "Rattacher au projet et archiver les pièces jointes" }],
    estEnvoye: false, attenteProposee: false, indiceAttente: "", nature: "Réunion", tickets: [] } },
];

/** Clients de démonstration (domaines fictifs en .example, à remplacer par les vrais dans Réglages). */
export const CLIENTS = [
  { id: "c1", nom: "Action contre la Faim", domaines: ["acf.example"], poids: 5, delaiRelance: 3 },
  { id: "c2", nom: "Global Antibiotic Research and Development Partnership", domaines: ["gardp.example"], poids: 4, delaiRelance: 3 },
  { id: "c3", nom: "Institut Européen de Coopération et de Développement", domaines: ["iecd.example"], poids: 3, delaiRelance: 3 },
  { id: "c4", nom: "Fondation Hans Wilsdorf", domaines: [], poids: 3, delaiRelance: 3 },
  { id: "c5", nom: "Jakob und Emma Windler-Stiftung", domaines: [], poids: 2, delaiRelance: 3 },
  { id: "c6", nom: "Agronutrition", domaines: [], poids: 3, delaiRelance: 5 },
  { id: "c7", nom: "Reporters sans frontières", domaines: [], poids: 3, delaiRelance: 3 },
  { id: "c8", nom: "FAGI", domaines: [], poids: 3, delaiRelance: 3 },
];
