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
  /** « Demande », « Question », « Notification Jira »… ; vide si non reconnue. */
  nature: string;
  /** Tickets Jira cités (« AMS-214 »). */
  tickets: string[];
}

/** Mode du projet (décision A32) : "" si non précisé. */
export type ModeProjet = "run" | "build" | "";

export interface ProjetResume {
  id: string;
  nom: string;
  client: string;
  mode: ModeProjet;
  /** Modules du projet, par exemple ["AMS", "PIFI"] pour ACF. */
  modules: string[];
  sante: Sante;
  prochaineEcheance: { date: DateIso; libelle: string } | null;
  budget: Budget;
  /** Faux pour un projet en build : estimé et vendu tel quel, il n'a ni enveloppe ni alerte budgétaire. */
  suiviEnveloppe: boolean;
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

/** Une chose à faire autour d'une livraison : émettre le PV, ou dire à la collègue de facturer. */
export interface Livraison {
  jalonId: string;
  projetId: string;
  projet: string;
  etat: "pv-a-emettre" | "facturation";
  libelle: string;
  message: string;
  depuis: DateIso;
  joursOuvres: number;
  devis: string | null;
  /** Message à coller dans un mail à la collègue (vide pour un PV à émettre). */
  copie: string;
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
  /** PV à émettre et facturations à demander, du plus ancien au plus récent. */
  livraisons: Livraison[];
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
  /** Nature reconnue du mail : « Demande », « Question », « Réponse », « Information »… */
  nature: string;
  /** Tickets Jira cités (« AMS-214 »). */
  tickets: string[];
}

export interface VueBoite {
  elements: ElementBoite[];
  /** Projets actifs, par ordre alphabétique, pour corriger la proposition. */
  projets: { id: string; nom: string }[];
  /** Éléments à valider en tout ; `elements` n'en porte que les plus récents (300 au plus). */
  total: number;
  /** Mails à valider dont le projet est nommé entre crochets dans l'objet : rangeables d'un coup. */
  surs: number;
  /** Mails déjà rangés automatiquement, annulables en bloc. */
  rangesAutomatiquement: number;
  /** Classements validés à la main, pour le taux de corrections. */
  classes: number;
  /** Parmi eux, ceux où le projet proposé a été changé. */
  corriges: number;
  /** Mails à valider datés d'avant le mois dernier : rangés sans action, hors de la vue du jour. */
  archives: number;
}

/** Ce que l'initialisation reprendrait, pour un projet. */
export interface ProjetSuivi {
  projet: string;
  /** Le projet n'existe pas encore : il sera créé. */
  aCreer: boolean;
  devis: number;
  devisSignes: number;
  pv: number;
}

/** Aperçu de l'initialisation des devis et des PV depuis le fichier de suivi partagé. */
export interface ApercuSuivi {
  fichier: string;
  depuis: DateIso;
  projets: ProjetSuivi[];
  devis: number;
  pv: number;
  dejaPresents: number;
  /** Domaines de messagerie qui seront appris pour reconnaître les mails des clients. */
  domaines: number;
  avantLaDate: number;
  annules: number;
  autresClients: number;
  message: string;
}

/** État du branchement Outlook (macro) et du dossier de dépôt surveillé. */
export interface EtatOutlook {
  dossier: string;
  /** Fichiers qui attendent d'être pris par Cockpit. */
  enAttente: number;
  /** Fichiers que Cockpit n'a pas pu lire (dossier « Illisibles »). */
  illisibles: number;
  /** Dernier envoi de la macro, en heure locale (AAAA-MM-JJTHH:MM) ; null si jamais. */
  dernierRecu: string | null;
  macroDetectee: boolean;
}

export interface ResultatSynchro {
  message: string;
  recus: number;
  illisibles: number;
  reclasses: number;
  ranges: number;
  aValider: number;
}

/** Sauvegardes chiffrées disponibles pour une restauration guidée. */
export interface SauvegardeDispo {
  nom: string;
  libelle: string;
  tailleMo: number;
}

export interface ListeSauvegardes {
  sauvegardes: SauvegardeDispo[];
  /** Une restauration est programmée pour la prochaine ouverture. */
  restaurationProgrammee: boolean;
}

export interface ResultatSuivi {
  message: string;
  devis: number;
  pv: number;
  projetsCrees: number;
}

/** Choix de l'import d'une archive Outlook. */
export interface OptionsArchive {
  /** Ranger tout de suite les mails dont le projet est nommé entre crochets dans l'objet (les archives, d'avant le mois dernier, sans action). */
  rangerAuto: boolean;
  /** Ne pas importer les mails dont l'objet ne nomme aucun projet entre crochets. */
  ignorerSansProjet: boolean;
}

export interface ResultatImportArchive {
  message: string;
  erreurs: string[];
  nouveaux?: number;
  doublons?: number;
  ranges?: number;
  ecartes?: number;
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

// ---------- Saisie : fiche projet et réglages ----------

export type Priorite = "haute" | "normale" | "basse";
export type StatutProjet = "actif" | "termine" | "archive";

export interface Seuils {
  /** Pourcentages du budget prévu (85 et 100 par défaut). */
  seuilAlerte: number;
  seuilCritique: number;
  /** Échéance « proche », en jours ouvrés. */
  joursEcheanceProche: number;
  /** Les tâches en retard comptent dans la santé (décision A28). */
  tachesEnRetard: boolean;
}

/** Cycle de vie d'un test de recette (CDC §5). */
export type StatutTest = "a-preparer" | "pret" | "en-cours" | "ok" | "ko" | "revalidation";

export interface TestFiche {
  id: string;
  titre: string;
  scenario: string;
  resultatAttendu: string;
  resultatObtenu: string;
  exigence: string | null;
  versionTestee: string | null;
  statut: StatutTest;
  livraisonId: string | null;
  livraison: string | null;
  /** Tâche de correction créée automatiquement quand le test est KO. */
  tacheCorrectionId: string | null;
  majLe: DateIso | null;
  /** Statuts que le cycle de vie autorise ensuite. */
  suivants: StatutTest[];
}

/** Une livraison à venir, pour la vue Livraisons : jauge de préparation, état prête, brouillon de message au client. */
export interface LivraisonAVenir {
  jalonId: string;
  projetId: string;
  projet: string;
  libelle: string;
  date: DateIso;
  typePv: "recette" | "mep";
  testsPrevus: number;
  testsOk: number;
  testsKo: number;
  /** « 14 sur 18 tests OK ». */
  jauge: string;
  pretLe: DateIso | null;
  forcageMotif: string | null;
  /** Pourquoi la livraison ne peut pas être déclarée prête sans forcer ; null s'il n'y a pas d'obstacle. */
  obstaclePret: string | null;
  enRetard: boolean;
  /** Brouillon de message au client, à copier : jamais envoyé automatiquement. */
  brouillon: string;
}

/** Où en est une livraison : PV à émettre, PV chez le client, facturation à demander… */
export type EtatLivraison = "non-concernee" | "a-venir" | "pv-a-emettre" | "pv-attendu" | "facturation" | "terminee";

export interface JalonFiche {
  id: string;
  libelle: string;
  date: DateIso;
  type: "jalon" | "livraison";
  atteint: boolean;
  module: string | null;
  /** Livraison qui appelle un PV : « livraison » ou « à livrer » dans le libellé, ou MEP. */
  livrable: boolean;
  /** Type de PV attendu (choisi, sinon déduit du libellé) ; null si la livraison n'appelle pas de PV. */
  typePv: "recette" | "mep" | null;
  /** Type de PV choisi par l'utilisateur ; null = déduit du libellé. */
  typePvChoisi: "recette" | "mep" | null;
  sansPv: boolean;
  facturable: boolean;
  devisId: string | null;
  devisLibelle: string | null;
  pvEnvoyeLe: DateIso | null;
  pvSigneLe: DateIso | null;
  pvNumero: string | null;
  facturationDemandeeLe: DateIso | null;
  etatLivraison: EtatLivraison;
  testsPrevus: number;
  testsOk: number;
  testsKo: number;
  pretLe: DateIso | null;
  forcageMotif: string | null;
  obstaclePret: string | null;
}

/**
 * Étape d'un lot d'évolutions : souhaits regroupés par le client, estimation interne, estimation à valider par le client,
 * devis transmis, devis signé. Seuls les lots signés comptent dans l'enveloppe.
 */
export type EtapeLot = "souhaits" | "estimation" | "validation" | "devis" | "signe";

/** Lot d'évolutions ou ligne budgétaire, en jours. */
export interface Lot {
  id: string;
  libelle: string;
  prevu: number;
  consomme: number;
  resteAFaire: number;
  majLe: DateIso;
  module: string | null;
  etape: EtapeLot;
  /** Étiquette Jira qui regroupe les tickets du lot, par exemple « RSF_2027-1 ». */
  etiquette: string | null;
  /** Tickets encore ouverts qui portent cette étiquette. */
  ticketsOuverts: number;
}

export interface AvenantFiche {
  id: string;
  libelle: string;
  jours: number;
  signe: boolean;
  /** Budget en plus du contrat : devis ou avenant (vocabulaire de l'utilisateur). */
  nature: "devis" | "avenant";
  /** Numéro porté par le devis (« D-2026-014 »), que les PV rappellent. */
  numero: string | null;
  dateDevis: DateIso | null;
  montantEuros: number | null;
}

export interface TacheFiche {
  id: string;
  titre: string;
  echeance: DateIso | null;
  priorite: Priorite;
  faite: boolean;
  /** Référence du ticket d'origine, s'il vient d'un outil de support. */
  reference: string | null;
  statut: string | null;
  module: string | null;
}

export interface FicheProjet {
  id: string;
  nom: string;
  clientId: string;
  methode: string;
  mode: ModeProjet;
  modules: string[];
  statut: StatutProjet;
  budgetInitial: number;
  motsCles: string[];
  lienClaude: string | null;
  seuils: Seuils;
  resume: ProjetResume;
  jalons: JalonFiche[];
  lots: Lot[];
  avenants: AvenantFiche[];
  taches: TacheFiche[];
  echanges: Echange[];
  tests: TestFiche[];
}

export interface ClientFiche {
  id: string;
  nom: string;
  domaines: string[];
  poids: number;
  delaiRelance: number;
  /** Nombre de projets rattachés. */
  projets: number;
}

export interface RegleFiche {
  id: string;
  type: "expediteur" | "domaine" | "motCle" | "prefixe";
  valeur: string;
  projetId: string;
  projet: string;
  libelle: string;
}

export interface ImportFiche {
  id: string;
  /** Date et heure locales, AAAA-MM-JJTHH:mm. */
  date: string;
  nomFichier: string;
  compteRendu: string;
  annule: boolean;
  annulable: boolean;
}

export interface AbsenceFiche {
  id: string;
  debut: DateIso;
  fin: DateIso;
  type: "conge" | "rtt" | "autre";
  debutApresMidi: boolean;
  finMidi: boolean;
  libelle: string;
}

export interface Reglages {
  nom: string;
  adresses: string[];
  lundiPentecoteTravaille: boolean;
  feriesAlsaceMoselle: boolean;
  absences: AbsenceFiche[];
  /** Collègue à prévenir pour facturer une fois le PV signé (« Julie »). */
  nomFacturation: string;
  /** « aucun », « surs » ou « probables » : jusqu'où les mails sont rangés sans validation à l'import. */
  rangementAuto: "aucun" | "surs" | "probables";
  /** Les réponses automatiques sont ignorées à l'import. */
  ignorerReponsesAutomatiques: boolean;
}

export interface ProjetListe {
  id: string;
  nom: string;
  client: string;
  statut: StatutProjet;
  mode: ModeProjet;
}

export interface Methode {
  nom: string;
  disponible: boolean;
  precision: string;
}

export interface Referentiel {
  projets: ProjetListe[];
  clients: ClientFiche[];
  regles: RegleFiche[];
  imports: ImportFiche[];
  reglages: Reglages;
  methodes: Methode[];
}

export interface ResultatRecherche {
  id: string;
  projetId: string;
  projet: string;
  titre: string;
  /** Extrait, mots trouvés entre crochets. */
  extrait: string;
  date: DateIso | null;
}

// Saisies envoyées à l'hôte (id null = création).

export interface SaisieProjet {
  id: string | null;
  nom: string;
  clientId: string;
  methode: string;
  statut: StatutProjet;
  budgetInitial: number;
  motsCles: string[];
  lienClaude: string | null;
  seuilAlerte: number;
  seuilCritique: number;
  joursEcheanceProche: number;
  tachesEnRetard: boolean;
  mode: ModeProjet;
  modules: string[];
}

export interface SaisieClient {
  id: string | null;
  nom: string;
  domaines: string[];
  poids: number;
  delaiRelance: number;
}

export interface SaisieJalon {
  id: string | null;
  projetId: string;
  libelle: string;
  date: DateIso;
  type: "jalon" | "livraison";
  atteint: boolean;
  /** Garder la date même si elle tombe un jour non ouvré (après avertissement, CDC §16). */
  confirmerJourNonOuvre: boolean;
  module: string | null;
  typePv: "recette" | "mep" | null;
  devisId: string | null;
  sansPv: boolean;
  facturable: boolean;
}

export interface SaisieTest {
  id: string | null;
  projetId: string;
  livraisonId: string | null;
  titre: string;
  scenario: string;
  resultatAttendu: string;
  resultatObtenu: string;
  exigence: string | null;
  versionTestee: string | null;
}

export interface SaisieStatutTest {
  testId: string;
  statut: StatutTest;
  resultatObtenu: string | null;
  versionTestee: string | null;
}

/** Déclare une livraison prête ; forcer exige un motif, consigné. annuler retire l'état prête. */
export interface SaisieLivraisonPrete {
  jalonId: string;
  forcer: boolean;
  motif: string | null;
  annuler: boolean;
}

/** Avancement du PV d'une livraison. « retour » annule la dernière étape. */
export interface SaisieLivraison {
  jalonId: string;
  etape: "pv-envoye" | "pv-signe" | "facturation-demandee" | "retour";
  date: DateIso | null;
  numero: string | null;
}

export interface SaisieLot {
  id: string | null;
  projetId: string;
  libelle: string;
  prevu: number;
  consomme: number;
  resteAFaire: number;
  module: string | null;
  etape: EtapeLot | null;
  etiquette: string | null;
}

export interface SaisieAvenant {
  id: string | null;
  projetId: string;
  libelle: string;
  jours: number;
  signe: boolean;
  nature: "devis" | "avenant";
  numero: string | null;
  dateDevis: DateIso | null;
  montantEuros: number | null;
}

export interface SaisieTache {
  id: string | null;
  projetId: string | null;
  titre: string;
  echeance: DateIso | null;
  priorite: Priorite;
  faite: boolean;
  confirmerJourNonOuvre: boolean;
  module: string | null;
}

export interface SaisieReglages {
  nom: string;
  adresses: string[];
  lundiPentecoteTravaille: boolean;
  feriesAlsaceMoselle: boolean;
  nomFacturation: string;
  /** « aucun », « surs » ou « probables » : jusqu'où les mails sont rangés sans validation à l'import. */
  rangementAuto: "aucun" | "surs" | "probables";
  /** Les réponses automatiques sont ignorées à l'import. */
  ignorerReponsesAutomatiques: boolean;
}

export interface SaisieAbsence {
  id: string | null;
  debut: DateIso;
  fin: DateIso;
  type: "conge" | "rtt" | "autre";
  debutApresMidi: boolean;
  finMidi: boolean;
}

export type EntiteSupprimable = "test" | "projet" | "client" | "jalon" | "lot" | "avenant" | "tache" | "absence" | "regle";

export type Commande =
  | { type: "projet.enregistrer"; saisie: SaisieProjet }
  | { type: "client.enregistrer"; saisie: SaisieClient }
  | { type: "jalon.enregistrer"; saisie: SaisieJalon }
  | { type: "lot.enregistrer"; saisie: SaisieLot }
  | { type: "avenant.enregistrer"; saisie: SaisieAvenant }
  | { type: "livraison.avancer"; saisie: SaisieLivraison }
  | { type: "test.enregistrer"; saisie: SaisieTest }
  | { type: "test.statut"; saisie: SaisieStatutTest }
  | { type: "livraison.prete"; saisie: SaisieLivraisonPrete }
  | { type: "tache.enregistrer"; saisie: SaisieTache }
  | { type: "reglages.enregistrer"; saisie: SaisieReglages }
  | { type: "absence.enregistrer"; saisie: SaisieAbsence }
  | { type: "regle.modifier"; id: string; projetId: string }
  | { type: "supprimer"; entite: EntiteSupprimable; id: string }
  | { type: "restaurer"; entite: EntiteSupprimable; id: string }
  | { type: "import.annuler"; id: string };

/**
 * Résultat d'une commande : message de confirmation, ou avertissement à confirmer
 * (date non ouvrée) avec la date proposée à la place ; enregistre = false dans ce cas.
 */
export interface ResultatSaisie {
  message: string;
  id: string | null;
  avertissement: string | null;
  dateProposee: DateIso | null;
  enregistre: boolean;
}

/** Saisie refusée par l'hôte : message clair et champ concerné, pour l'afficher à côté. */
export class ErreurSaisie extends Error {
  constructor(message: string, public readonly champ: string | null = null) {
    super(message);
    this.name = "ErreurSaisie";
  }
}

/** Dossier d'une archive Outlook (.pst), avec le nombre de messages qu'il contient directement. */
export interface DossierArchive {
  chemin: string;
  nom: string;
  profondeur: number;
  messages: number;
}

/** Contenu d'une archive Outlook : les dossiers à cocher pour choisir ce qu'on importe. */
export interface ApercuArchive {
  nomFichier: string;
  taille: number;
  totalMessages: number;
  dossiers: DossierArchive[];
}

/** Événements poussés par le bus de l'hôte : les vues se rafraîchissent sans rechargement (CDC §8). */
export type Evenement =
  | { type: "actions.modifiees" }
  | { type: "relances.modifiees" }
  | { type: "import.termine"; nouveaux: number; doublons: number }
  | { type: "boite.modifiee" }
  | { type: "donnees.modifiees"; projetId: string | null }
  /** Ctrl+Alt+N pressé dans une autre application : ouvrir la saisie rapide. */
  | { type: "saisie.rapide" }
  /** Le dossier de dépôt surveillé a importé des fichiers. */
  | { type: "depot.importe"; message: string }
  /** 9 h un jour ouvré, si rien n'a été importé aujourd'hui. */
  | { type: "rappel.import"; message: string }
  /** Avancement d'un gros import (archive Outlook) : messages traités sur le total estimé. */
  | { type: "import.progression"; fait: number; total: number };

export interface Pont {
  /** Nom de la source affiché en pied de barre latérale. */
  readonly source: "application" | "demonstration";
  instantane(): Promise<Instantane>;
  marquerAction(id: string, faite: boolean): Promise<void>;
  reporterRelance(id: string, joursOuvres: 1 | 3 | 7): Promise<{ reprise: DateIso }>;
  marquerRelanceRecue(id: string): Promise<void>;
  /** Annule la dernière modification de relance (report ou réception). */
  annulerRelance(id: string): Promise<void>;
  /** `archives` : afficher les mails d'avant le mois dernier plutôt que ceux du mois et du mois dernier. */
  boite(archives?: boolean): Promise<VueBoite>;
  /** Importe des fichiers déposés ; renvoie « 12 nouveaux, 3 doublons » et les fichiers illisibles. */
  importerFichiers(fichiers: FichierDepose[]): Promise<{ message: string; erreurs: string[]; nouveaux?: number; doublons?: number }>;
  /** Importe un texte collé (Ctrl+V), découpé par message s'il vient de Teams. */
  /** Ouvre le sélecteur de fichier de Windows pour une archive Outlook ; null si l'utilisateur annule. */
  choisirArchive(): Promise<{ chemin: string; nom: string } | null>;
  /** Dossiers de l'archive et nombre de messages, sans rien importer. */
  analyserArchive(chemin: string): Promise<ApercuArchive>;
  /** Importe les dossiers cochés, à partir d'une date : un seul import, annulable en bloc. */
  importerArchive(chemin: string, dossiers: string[], depuis: DateIso | null, total: number, options: OptionsArchive): Promise<ResultatImportArchive>;
  /** Lit le fichier de suivi des devis et PV (.xlsx) et dit ce qui serait repris à partir d'une date ; n'écrit rien. */
  analyserSuivi(nom: string, contenuBase64: string, depuis: DateIso): Promise<ApercuSuivi>;
  /** Crée les projets manquants, les devis et les PV du fichier analysé. */
  initialiserSuivi(depuis: DateIso): Promise<ResultatSuivi>;
  annulerInitialisationSuivi(): Promise<ResultatTraitement>;
  /** Synchroniser maintenant : prend ce qui attend dans le dossier de dépôt, refait les propositions, range ce qui est sûr ou probable. */
  synchroniser(): Promise<ResultatSynchro>;
  etatOutlook(): Promise<EtatOutlook>;
  /** Crée un sous-dossier par projet actif dans le dépôt, pour y glisser les mails du dossier Outlook du même nom. */
  preparerDepot(): Promise<{ dossier: string; projets: string[]; message: string }>;
  /** Ouvre le dossier de dépôt dans l'Explorateur Windows. */
  ouvrirDepot(): Promise<{ dossier: string }>;
  /** Code VBA de la macro Outlook, à coller dans ThisOutlookSession. */
  macroOutlook(): Promise<{ texte: string }>;
  /** Enregistre la macro dans Documents\\Cockpit. */
  enregistrerMacro(): Promise<{ chemin: string; message: string }>;
  sauvegardes(): Promise<ListeSauvegardes>;
  /** Programme la restauration d'une sauvegarde à la prochaine ouverture de Cockpit ; la base actuelle est conservée à côté. */
  restaurerSauvegarde(nom: string): Promise<{ message: string }>;
  annulerRestauration(): Promise<void>;
  /** Enregistre un export CSV dans Documents\Cockpit ; renvoie le chemin écrit. */
  exporterFichier(nom: string, contenu: string): Promise<{ chemin: string; message: string }>;
  /** Range d'un coup les mails dont l'objet nomme un projet entre crochets : ni tâche ni attente n'est créée. */
  rangerSurs(): Promise<{ message: string; ranges: number }>;
  /** Remet dans la boîte d'entrée les mails rangés automatiquement. */
  annulerRangementAuto(): Promise<ResultatTraitement>;
  importerTexte(texte: string): Promise<{ message: string; erreurs: string[] }>;
  validerElement(id: string, projetId: string, attente: boolean): Promise<ResultatTraitement>;
  ignorerElement(id: string): Promise<ResultatTraitement>;
  /** Annule le dernier classement ou le dernier « Ignorer » ; null s'il n'y a rien à annuler. */
  annulerDernierClassement(): Promise<ResultatTraitement | null>;
  fiche(projetId: string): Promise<FicheProjet>;
  referentiel(): Promise<Referentiel>;
  /** Livraisons à venir de tous les projets, avec leur jauge de préparation. */
  livraisons(): Promise<LivraisonAVenir[]>;
  /** Recherche plein texte dans les échanges classés (mails, captures, textes collés). */
  rechercher(texte: string): Promise<ResultatRecherche[]>;
  /** Exécute une saisie ; rejette avec ErreurSaisie si elle est refusée. */
  executer(commande: Commande): Promise<ResultatSaisie>;
  abonner(ecouteur: (evenement: Evenement) => void): () => void;
}
