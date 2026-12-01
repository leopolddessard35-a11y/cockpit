/**
 * Contrat entre l'interface et l'hôte .NET.
 *
 * L'interface ne contient AUCUNE règle métier : santé, tri par urgence, jours ouvrés, budgets et
 * relances sont calculés par le domaine C# et arrivent ici déjà prêts à afficher.
 * Deux implémentations : le pont WebView2 (application Windows) et le pont de démonstration (aperçu).
 */

export type NiveauSante = "rouge" | "orange" | "vert";

/** Date au format ISO AAAA-MM-JJ. */
export type DateIso = string;

export interface Sante {
  niveau: NiveauSante;
  /** Raison principale (« Budget consommé à 104 % du prévu (125 j sur 120 j). »). */
  raison: string;
  /** Texte de l'info-bulle, toutes causes comprises. */
  infoBulle: string;
}

export interface Budget {
  /** En jours (décision n° 5). Prévu = initial + avenants signés. */
  prevu: number;
  consomme: number;
  resteAFaire: number;
  projection: number;
  ecart: number;
  ecartPourcent: number;
  pourcentage: number;
  avenants: string;
  /** Date de la dernière mise à jour des lignes, ou null si aucune ligne n'est saisie. */
  majLe: DateIso | null;
  lignes: { libelle: string; prevu: number; consomme: number; resteAFaire: number }[];
}

export interface Echange {
  date: DateIso;
  sens: "Reçu" | "Envoyé";
  objet: string;
  contact: string;
}

export interface ProjetResume {
  id: string;
  nom: string;
  client: string;
  sante: Sante;
  prochaineEcheance: { date: DateIso; libelle: string } | null;
  budget: Budget;
  depuisLundi: string;
  blocage: string;
  aDecider: string;
  attente: string;
  decisions: string[];
  echanges: Echange[];
}

export type TypeElement = "Tâche" | "Test" | "Livraison";

export interface Action {
  id: string;
  titre: string;
  /** null pour une tâche saisie sans projet (saisie rapide). */
  projetId: string | null;
  type: TypeElement;
  echeance: DateIso | null;
  faite: boolean;
}

export interface EcheanceProche {
  date: DateIso;
  libelle: string;
  projetId: string;
  precision: string;
}

export interface Jalon {
  projetId: string;
  date: DateIso;
  libelle: string;
  type: "jalon" | "livraison";
}

export interface Relance {
  id: string;
  projetId: string;
  contact: string;
  /** Phrase d'explication (« Livraison du 11/12 dépend de cette validation, sans réponse depuis 6 jours ouvrés. »). */
  raison: string;
  envoyeLe: DateIso;
  joursAttente: number;
  niveau: "Rappel courtois" | "Relance ferme" | "Escalade vers un responsable";
  relancesFaites: number;
  /** Détail du score : échéance /40, ancienneté /25, santé /20, poids client /15. */
  score: { echeance: number; anciennete: number; sante: number; client: number };
  brouillon: string;
  butoir: DateIso;
}

export interface JourFerie {
  date: DateIso;
  libelle: string;
}

/** Tout ce qu'affichent Aujourd'hui et le tableau de bord, à un instant donné. */
export interface Instantane {
  aujourdhui: DateIso;
  /** Fraîcheur des données (« hier 17 h »). */
  dernierImport: string;
  /** Projets triés du plus urgent au plus serein (ordre calculé par le domaine). */
  projets: ProjetResume[];
  actions: Action[];
  echeances: EcheanceProche[];
  jalons: Jalon[];
  /** Relances du jour, triées par score, 5 au maximum. */
  relances: Relance[];
  /** Jours ouvrés à venir pour l'histogramme de charge (aujourd'hui compris). */
  joursOuvresAVenir: DateIso[];
  /** Jours fériés de la période affichée par la frise. */
  feries: JourFerie[];
  /** Premier jour (lundi) de la frise de 6 semaines. */
  debutFrise: DateIso;
}

/** Élément de la boîte d'entrée, en attente de validation (CDC §3). */
export interface ElementBoite {
  id: string;
  type: "Mail reçu" | "Mail envoyé" | "Réunion" | "Capture" | "Tableur" | "Texte collé" | "Synthèse Claude";
  titre: string;
  /** Provenance lisible (« Marc Teyssier · bati-sud.example », « À Inès Combes · … »). */
  de: string;
  date: DateIso | null;
  /** Extrait du texte, texte reconnu par OCR ou colonnes repérées. */
  extrait: string;
  /** Projet proposé par l'application, ou null si aucun n'est reconnu. */
  projetPropose: string | null;
  /** Raison de la proposition, toujours affichée. */
  raison: string;
  actions: { libelle: string }[];
  estEnvoye: boolean;
  /** Case « J'attends une réponse » pré-cochée (mail envoyé contenant une demande). */
  attenteProposee: boolean;
  indiceAttente: string;
}

export interface VueBoite {
  elements: ElementBoite[];
  /** Projets actifs, par ordre alphabétique, pour corriger la proposition. */
  projets: { id: string; nom: string }[];
}

/** Message prêt à afficher après une action, et règle de classement créée s'il y en a une. */
export interface ResultatTraitement {
  message: string;
  regleCreee: string | null;
}

export interface FichierDepose {
  nom: string;
  /** Contenu encodé en base64. */
  contenuBase64: string;
}

/** Événements poussés par le bus de l'hôte : les vues se rafraîchissent sans rechargement (CDC §8). */
export type Evenement =
  | { type: "actions.modifiees" }
  | { type: "relances.modifiees" }
  | { type: "import.termine"; nouveaux: number; doublons: number }
  | { type: "boite.modifiee" };

export interface Pont {
  /** Nom de la source affiché en pied de barre latérale. */
  readonly source: "application" | "demonstration";
  instantane(): Promise<Instantane>;
  marquerAction(id: string, faite: boolean): Promise<void>;
  reporterRelance(id: string, joursOuvres: 1 | 3 | 7): Promise<{ reprise: DateIso }>;
  marquerRelanceRecue(id: string): Promise<void>;
  /** Annule la dernière modification de relance (report ou réception). */
  annulerRelance(id: string): Promise<void>;
  boite(): Promise<VueBoite>;
  /** Importe des fichiers déposés ; renvoie « 12 nouveaux, 3 doublons » et les fichiers illisibles. */
  importerFichiers(fichiers: FichierDepose[]): Promise<{ message: string; erreurs: string[] }>;
  /** Importe un texte collé (Ctrl+V), découpé par message s'il vient de Teams. */
  importerTexte(texte: string): Promise<{ message: string; erreurs: string[] }>;
  validerElement(id: string, projetId: string, attente: boolean): Promise<ResultatTraitement>;
  ignorerElement(id: string): Promise<ResultatTraitement>;
  /** Annule le dernier classement ou le dernier « Ignorer » ; null s'il n'y a rien à annuler. */
  annulerDernierClassement(): Promise<ResultatTraitement | null>;
  abonner(ecouteur: (evenement: Evenement) => void): () => void;
}
