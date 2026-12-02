import {
  ErreurSaisie,
  type AbsenceFiche, type Action, type ApercuArchive, type AvenantFiche, type ClientFiche, type Commande, type DateIso, type Evenement,
  type FicheProjet, type ImportFiche, type LivraisonAVenir, type Instantane, type JalonFiche, type Livraison, type Lot, type ModeProjet, type Pont, type Priorite,
  type ProjetResume, type Referentiel, type RegleFiche, type ResultatSaisie, type ResultatTraitement, type StatutProjet, type StatutTest, type TestFiche,
} from "../pont/contrat";
import { estLivrable, etatLivraison, libellePv, typeDePv } from "../livraisons";
import { LIBELLE_STATUT_TEST, SUIVANTS_TEST, obstacle, preparation, refusTransition, transitionAutorisee } from "../recette";
import {
  ACTIONS, AUJOURDHUI, BOITE, BUDGETS_INITIAUX, CLIENTS, DEBUT_FRISE, ECHEANCES, FERIES, JALONS, JOURS_OUVRES_A_VENIR, LIGNES, PROJETS, RELANCES,
} from "./donnees";

/**
 * Pont de démonstration : sert le jeu de données des maquettes en mémoire, pour l'aperçu dans un navigateur
 * et pour les tests de l'interface. Les saisies modifient cette mémoire le temps de la visite ; rien n'est enregistré.
 * Les règles de saisie reprennent celles du moteur C# (messages identiques), en version simplifiée.
 */

// ---------- Réplique minimale du calendrier (l'application utilise Cockpit.Domain.Calendrier) ----------
const FERIES_DEMO = new Map([["2026-12-25", "Noël"], ["2027-01-01", "Jour de l'an"]]);
const JOURS = ["dimanche", "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi"];
const date = (iso: DateIso) => new Date(`${iso}T12:00:00Z`);
const iso = (d: Date) => d.toISOString().slice(0, 10);
const jm = (d: DateIso) => `${d.slice(8, 10)}/${d.slice(5, 7)}`;
const jourLong = (d: DateIso) => `${JOURS[date(d).getUTCDay()]} ${jm(d)}`;
const decaler = (d: DateIso, n: number) => {
  const x = date(d);
  x.setUTCDate(x.getUTCDate() + n);
  return iso(x);
};

function ajouterJoursOuvres(depart: DateIso, n: number): DateIso {
  let d = depart;
  while (n > 0) {
    d = decaler(d, 1);
    if (date(d).getUTCDay() % 6 !== 0 && !FERIES_DEMO.has(d)) n--;
  }
  return d;
}

const nombre = (n: number) => String(n).replace(".", ",");
const accord = (n: number, s: string, p: string) => (n < 2 ? s : p);
const normaliser = (s: string) => s.normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase().trim();

interface ProjetDemo {
  id: string; nom: string; clientId: string; methode: string; mode: ModeProjet; modules: string[]; statut: StatutProjet; budgetInitial: number;
  motsCles: string[]; lienClaude: string | null; seuilAlerte: number; seuilCritique: number; joursEcheanceProche: number;
  tachesEnRetard: boolean; source: ProjetResume | null;
}
interface TacheDemo { id: string; projetId: string | null; titre: string; type: Action["type"]; echeance: DateIso | null; priorite: Priorite; faite: boolean; reference: string | null; statut: string | null; module: string | null }

export function creerPontDemo(options: { delaiMs?: number } = {}): Pont {
  const ecouteurs = new Set<(e: Evenement) => void>();
  const attendre = <T>(valeur: T) =>
    new Promise<T>((r) => (options.delaiMs ? setTimeout(() => r(valeur), options.delaiMs) : r(valeur)));
  const emettre = (e: Evenement) => ecouteurs.forEach((f) => f(e));
  const modifie = (projetId: string | null) => emettre({ type: "donnees.modifiees", projetId });
  let compteur = 0;
  const nouvelId = (prefixe: string) => `${prefixe}-${++compteur}`;

  // ---------- État en mémoire ----------
  const clients: ClientFiche[] = CLIENTS.map((c) => ({ ...c, projets: 0 }));
  const projets: ProjetDemo[] = PROJETS.map((p) => ({
    id: p.id, nom: p.nom, clientId: clients.find((c) => c.nom === p.client)!.id, methode: "Libre", mode: p.mode, modules: [...p.modules], statut: "actif",
    budgetInitial: BUDGETS_INITIAUX[p.id] ?? 0, motsCles: [], lienClaude: null, seuilAlerte: 85, seuilCritique: 100, joursEcheanceProche: 5,
    tachesEnRetard: true, source: p,
  }));
  const jalons: (JalonFiche & { projetId: string })[] = JALONS.map((j, i) => ({
    id: `j${i + 1}`, projetId: j.projetId, libelle: j.libelle, date: j.date, type: j.type, atteint: false, module: j.module,
    livrable: false, typePv: null, typePvChoisi: null, sansPv: false, facturable: true, devisId: null, devisLibelle: null,
    // Données d'exemple : la MEP 2026-3 de RSF a son PV signé, la facturation reste à demander.
    pvEnvoyeLe: j.libelle === "MEP 2026-3" ? "2026-11-26" : null, pvSigneLe: j.libelle === "MEP 2026-3" ? "2026-11-27" : null,
    pvNumero: j.libelle === "MEP 2026-3" ? "PV-2026-027" : null, facturationDemandeeLe: null, etatLivraison: "non-concernee",
    testsPrevus: 0, testsOk: 0, testsKo: 0, pretLe: null, forcageMotif: null, obstaclePret: null,
  }));
  // Tests de recette d'exemple : la livraison de la reprise des contrats (GARDP) a 3 tests OK, 1 KO et 1 prêt.
  const livraisonGardp = jalons.find((j) => j.libelle.startsWith("Livraison de la reprise des contrats"))!.id;
  const tests: (TestFiche & { projetId: string })[] = [
    ["Import des contrats actifs depuis 2022", "ok"], ["Rapprochement par numéro de contrat", "ok"], ["Reprise des avenants", "ok"],
    ["Reprise des pièces jointes volumineuses", "ko"], ["Contrôle des doublons", "pret"],
  ].map(([titre, statut], i) => ({
    id: `te${i + 1}`, projetId: "p2", titre: titre!, scenario: "", resultatAttendu: "", resultatObtenu: statut === "ko" ? "Délai dépassé au-delà de 50 Mo" : "", exigence: null,
    versionTestee: "1.3.0.0", statut: statut as StatutTest, livraisonId: livraisonGardp, livraison: null, tacheCorrectionId: null, majLe: "2026-11-27", suivants: [],
  }));
  /** Recalcule ce qui dépend des règles : livrable, type de PV, état, devis lié, jauge de recette. */
  const completer = (j: JalonFiche): JalonFiche => {
    const livrable = estLivrable(j.libelle, j.type) && !j.sansPv;
    const devis = avenants.find((a) => a.id === j.devisId);
    const prep = preparation(tests.filter((t) => t.livraisonId === j.id).map((t) => t.statut));
    return {
      ...j, livrable, testsPrevus: prep.prevus, testsOk: prep.ok, testsKo: prep.ko, obstaclePret: estLivrable(j.libelle, j.type) ? obstacle(prep, j.libelle) : null, typePv: livrable ? typeDePv(j.libelle, j.type, j.typePvChoisi) : null,
      devisLibelle: devis ? (devis.numero ? `${devis.numero} · ${devis.libelle}` : devis.libelle) : null, etatLivraison: etatLivraison(j, AUJOURDHUI),
    };
  };
  const lots: (Lot & { projetId: string })[] = LIGNES.map((l) => ({ ...l }));
  const avenants: (AvenantFiche & { projetId: string })[] = [{ id: "av1", projetId: "p3", libelle: "Évolutions 2027 – suivi des formations", jours: 6, signe: false, nature: "devis", numero: "D-2026-041", dateDevis: "2026-11-24", montantEuros: null }];
  const taches: TacheDemo[] = ACTIONS.map((a) => ({
    id: a.id, projetId: a.projetId, titre: a.titre, type: a.type, echeance: a.echeance, priorite: a.prioritaire ? "haute" : "normale", faite: false,
    reference: a.reference, statut: a.reference ? "En cours" : null, module: a.module,
  }));
  const reglages = { nom: "Léopold", adresses: ["leopold@cabinet-conseil.example"], lundiPentecoteTravaille: false, feriesAlsaceMoselle: false, nomFacturation: "Julie", rangementAuto: "probables" as "aucun" | "surs" | "probables", ignorerReponsesAutomatiques: true };
  const absences: AbsenceFiche[] = [{ id: "ab1", debut: "2026-12-28", fin: "2026-12-31", type: "conge", debutApresMidi: false, finMidi: false, libelle: "Congé du 28/12 au 31/12 (4 jours ouvrés)" }];
  const regles: RegleFiche[] = [{ id: "r-1", type: "expediteur", valeur: "controle.gestion@acf.example", projetId: "p1", projet: "", libelle: "" }];
  const imports: ImportFiche[] = [
    { id: "im1", date: "2026-11-30T17:02", nomFichier: "Éléments reçus du 30-11 (6 mails).msg", compteRendu: "6 nouveaux, 2 doublons", annule: false, annulable: true },
    { id: "im2", date: "2026-11-27T09:14", nomFichier: "export-jira-27-11.csv", compteRendu: "1 nouveau, 0 doublon", annule: false, annulable: true },
    { id: "im3", date: "2026-10-20T08:51", nomFichier: "suivi-lots-evolutions-octobre.xlsx", compteRendu: "1 nouveau, 0 doublon", annule: false, annulable: false },
  ];
  const corbeille = new Map<string, () => void>();
  const faites = new Set<string>();
  const masquees = new Set<string>();
  const traites: string[] = [];
  const rangesAuto: string[] = [];
  const estSur = (b: { element: { titre: string; type: string; projetPropose: string | null } }) =>
    /\[[^\]]+\]/.test(b.element.titre) && !!b.element.projetPropose && b.element.type.startsWith("Mail");

  const nomProjet = (id: string) => projets.find((p) => p.id === id)?.nom ?? "ce projet";
  const projetExistant = (id: string | null) => {
    const p = projets.find((x) => x.id === id);
    if (!p) throw new ErreurSaisie("Ce projet n'existe plus. Actualiser la vue.", "projetId");
    return p;
  };
  const requis = (valeur: string, champ: string, message: string) => {
    const v = valeur.trim();
    if (!v) throw new ErreurSaisie(message, champ);
    return v;
  };
  const jourNonOuvre = (d: DateIso): ResultatSaisie | null => {
    const absence = absences.find((a) => a.debut <= d && d <= a.fin);
    const ferie = FERIES_DEMO.get(d);
    const jour = date(d).getUTCDay();
    const motif = jour === 6 ? "samedi" : jour === 0 ? "dimanche" : ferie ? `jour férié : ${ferie}` : absence ? (absence.type === "rtt" ? "RTT" : "congé") : null;
    if (!motif) return null;
    let propose = decaler(d, -1);
    while (date(propose).getUTCDay() % 6 === 0 || FERIES_DEMO.has(propose) || absences.some((a) => a.debut <= propose && propose <= a.fin)) propose = decaler(propose, -1);
    return { message: "Rien n'a été enregistré.", id: null, avertissement: `Le ${jourLong(d)} n'est pas un jour ouvré (${motif}). Ramener l'échéance au ${jourLong(propose)} ?`, dateProposee: propose, enregistre: false };
  };
  /** Module choisi, ramené à l'orthographe du projet ; refusé s'il n'existe pas dans le projet. */
  const moduleDe = (projetId: string | null, module: string | null): string | null => {
    if (!module?.trim()) return null;
    const p = projetExistant(projetId);
    const trouve = p.modules.find((m) => normaliser(m) === normaliser(module));
    if (!trouve) throw new ErreurSaisie(`Le module « ${module.trim()} » n'existe pas dans « ${p.nom} ». Choisir un module de la liste, ou l'ajouter dans « Modifier le projet ».`, "module");
    return trouve;
  };
  const ok = (message: string, id: string | null = null): ResultatSaisie => ({ message, id, avertissement: null, dateProposee: null, enregistre: true });

  function retirer<T extends { id: string }>(liste: T[], id: string, message: (e: T) => string, projetId: (e: T) => string | null): ResultatSaisie {
    const i = liste.findIndex((e) => e.id === id);
    if (i < 0) throw new ErreurSaisie("Cet élément n'existe plus. Actualiser la vue.");
    const [element] = liste.splice(i, 1);
    corbeille.set(id, () => liste.splice(i, 0, element!));
    modifie(projetId(element!));
    return ok(message(element!), id);
  }

  // ---------- Vues calculées ----------
  function budget(p: ProjetDemo) {
    const toutes = lots.filter((l) => l.projetId === p.id);
    // Seuls les lots dont le devis est signé comptent dans l'enveloppe.
    const ls = toutes.filter((l) => l.etape === "signe");
    const av = avenants.filter((a) => a.projetId === p.id);
    const signes = av.filter((a) => a.signe);
    const prevu = (p.budgetInitial || ls.reduce((s, l) => s + l.prevu, 0)) + signes.reduce((s, a) => s + a.jours, 0);
    const consomme = ls.reduce((s, l) => s + l.consomme, 0);
    const resteAFaire = ls.reduce((s, l) => s + l.resteAFaire, 0);
    const projection = consomme + resteAFaire;
    const ecart = projection - prevu;
    const nonSignes = av.length - signes.length;
    const texte = av.length === 0 ? "aucun" : [signes.length ? `${signes.length} ${accord(signes.length, "signé", "signés")} (+${nombre(signes.reduce((s, a) => s + a.jours, 0))} j)` : "", nonSignes ? `${nonSignes} non ${accord(nonSignes, "signé", "signés")}` : ""].filter(Boolean).join(", ");
    return {
      prevu, consomme, resteAFaire, projection, ecart,
      ecartPourcent: prevu ? Math.round((ecart / prevu) * 100) : 0, pourcentage: prevu ? Math.round((consomme / prevu) * 100) : 0,
      avenants: texte, majLe: ls.length ? ls.map((l) => l.majLe).sort().at(-1)! : null,
      lignes: ls.map((l) => ({ libelle: l.libelle, prevu: l.prevu, consomme: l.consomme, resteAFaire: l.resteAFaire })),
    };
  }

  /** PV à émettre et facturations à demander, du plus ancien au plus récent (miroir de SuiviLivraisons). */
  function rappelsLivraison(ids: Set<string>): Livraison[] {
    const salutation = reglages.nomFacturation ? `Bonjour ${reglages.nomFacturation},` : "Bonjour,";
    const qui = reglages.nomFacturation || "la facturation";
    const jours = (depuis: DateIso) => Math.max(0, Math.round((Date.parse(`${AUJOURDHUI}T12:00:00Z`) - Date.parse(`${depuis}T12:00:00Z`)) / 86_400_000));
    return jalons.filter((j) => ids.has(j.projetId)).flatMap((j): Livraison[] => {
      const etat = completer(j).etatLivraison;
      const projet = projets.find((p) => p.id === j.projetId)!.nom;
      const pv = libellePv(typeDePv(j.libelle, j.type, j.typePvChoisi));
      const devis = avenants.find((a) => a.id === j.devisId);
      const ref = devis ? devis.numero ?? devis.libelle : null;
      const jm = (iso: DateIso) => `${iso.slice(8, 10)}/${iso.slice(5, 7)}`;
      if (etat === "pv-a-emettre")
        return [{ jalonId: j.id, projetId: j.projetId, projet, etat: "pv-a-emettre", libelle: j.libelle, message: `${pv} à émettre pour « ${j.libelle} », livré le ${jm(j.date)}.`, depuis: j.date, joursOuvres: jours(j.date), devis: ref, copie: "" }];
      if (etat === "facturation" && j.pvSigneLe)
        return [{
          jalonId: j.id, projetId: j.projetId, projet, etat: "facturation", libelle: j.libelle, depuis: j.pvSigneLe, joursOuvres: jours(j.pvSigneLe), devis: ref,
          message: `${pv} signé le ${jm(j.pvSigneLe)} : dire à ${qui} de facturer « ${j.libelle} ».`,
          copie: `${salutation}\n\nLe ${pv} de « ${j.libelle} » (${projet}) est signé depuis le ${j.pvSigneLe.split("-").reverse().join("/")}${ref ? `, devis ${ref}` : ""}. Peux-tu lancer la facturation ?\n\nMerci !`,
        }];
      return [];
    }).sort((a, b) => b.joursOuvres - a.joursOuvres || a.depuis.localeCompare(b.depuis));
  }

  function resume(p: ProjetDemo): ProjetResume {
    const prochain = jalons.filter((j) => j.projetId === p.id && !j.atteint && j.date >= AUJOURDHUI).sort((a, b) => a.date.localeCompare(b.date))[0];
    const base = p.source;
    return {
      id: p.id, nom: p.nom, client: clients.find((c) => c.id === p.clientId)?.nom ?? "", mode: p.mode, modules: p.modules,
      // Dans l'aperçu, la santé des projets des maquettes reste celle des maquettes ; un nouveau projet est vert.
      sante: base?.sante ?? { niveau: "vert", raison: "Aucune condition d'alerte.", infoBulle: "Vert : aucune condition d'alerte." },
      prochaineEcheance: prochain ? { date: prochain.date, libelle: prochain.libelle } : null,
      budget: budget(p), suiviEnveloppe: p.mode !== "build",
      depuisLundi: base?.depuisLundi ?? "Aucune activité depuis lundi.", blocage: base?.blocage ?? "Aucun.",
      aDecider: base?.aDecider ?? "Aucune question ouverte.", attente: base?.attente ?? "Aucune attente client.",
      decisions: base?.decisions ?? [], echanges: base?.echanges ?? [],
    };
  }

  const actifs = () => projets.filter((p) => p.statut === "actif");
  const RANG = { rouge: 0, orange: 1, vert: 2 } as const;

  return {
    source: "demonstration",
    instantane(): Promise<Instantane> {
      const resumes = actifs().map(resume).sort((a, b) =>
        RANG[a.sante.niveau] - RANG[b.sante.niveau] || (a.prochaineEcheance?.date ?? "9999").localeCompare(b.prochaineEcheance?.date ?? "9999"));
      const ids = new Set(resumes.map((r) => r.id));
      const horizon = JOURS_OUVRES_A_VENIR.at(-1)!;
      return attendre({
        aujourdhui: AUJOURDHUI,
        dernierImport: "hier 17 h",
        projets: resumes,
        actions: taches
          .filter((t) => !t.projetId || ids.has(t.projetId))
          .filter((t) => (!t.faite && !faites.has(t.id) && (!t.echeance || t.echeance <= horizon)) || faites.has(t.id))
          .sort((a, b) => (a.priorite === "haute" ? 0 : 1) - (b.priorite === "haute" ? 0 : 1) || (a.echeance ?? "9999").localeCompare(b.echeance ?? "9999"))
          .map((t) => ({ id: t.id, titre: t.reference ? `${t.reference} · ${t.titre}` : t.titre, projetId: t.projetId, type: t.type, echeance: t.echeance, faite: faites.has(t.id) })),
        echeances: ECHEANCES.filter((e) => ids.has(e.projetId)),
        jalons: jalons.filter((j) => ids.has(j.projetId) && j.date >= DEBUT_FRISE && j.date <= decaler(DEBUT_FRISE, 41)).map((j) => ({ projetId: j.projetId, date: j.date, libelle: j.libelle, type: j.type })),
        relances: RELANCES.filter((r) => !masquees.has(r.id) && ids.has(r.projetId)).slice(0, 5),
        livraisons: rappelsLivraison(ids),
        joursOuvresAVenir: JOURS_OUVRES_A_VENIR,
        feries: FERIES,
        debutFrise: DEBUT_FRISE,
      });
    },
    async marquerAction(id, faite) {
      if (faite) faites.add(id);
      else faites.delete(id);
      emettre({ type: "actions.modifiees" });
    },
    async reporterRelance(id, joursOuvres) {
      masquees.add(id);
      emettre({ type: "relances.modifiees" });
      return { reprise: ajouterJoursOuvres(AUJOURDHUI, joursOuvres) };
    },
    async marquerRelanceRecue(id) {
      masquees.add(id);
      emettre({ type: "relances.modifiees" });
    },
    async annulerRelance(id) {
      masquees.delete(id);
      emettre({ type: "relances.modifiees" });
    },
    async boite(archives = false) {
      const liste = actifs().map((p) => ({ id: p.id, nom: p.nom })).sort((a, b) => a.nom.localeCompare(b.nom, "fr"));
      const restants = archives ? [] : BOITE.filter((b) => !traites.includes(b.element.id));
      return attendre({
        elements: restants.map((b) => b.element), projets: liste, total: restants.length,
        surs: restants.filter(estSur).length, rangesAutomatiquement: rangesAuto.length, archives: 0, classes: traites.length - rangesAuto.length, corriges: 0,
      });
    },
    async analyserSuivi(nom, _contenu, depuis) {
      return {
        fichier: nom, depuis, domaines: 4,
        projets: [
          { projet: "ACF", aCreer: false, devis: 15, devisSignes: 14, pv: 10 },
          { projet: "FHW", aCreer: false, devis: 11, devisSignes: 10, pv: 2 },
          { projet: "GARDP", aCreer: false, devis: 7, devisSignes: 6, pv: 1 },
          { projet: "FAGI", aCreer: false, devis: 5, devisSignes: 3, pv: 1 },
        ],
        devis: 38, pv: 14, dejaPresents: 0, avantLaDate: 71, annules: 8, autresClients: 2171,
        message: "Aperçu : 38 devis et 14 PV à reprendre pour 4 projets. Dans l'application, le fichier est lu sur votre poste, sans envoi sur Internet.",
      };
    },
    async initialiserSuivi() {
      emettre({ type: "donnees.modifiees", projetId: null });
      return { message: "Aperçu : rien n'est créé ici. Dans l'application, les devis et les PV sont repris dans vos projets. Annulable d'un geste.", devis: 38, pv: 14, projetsCrees: 0 };
    },
    async annulerInitialisationSuivi(): Promise<ResultatTraitement> {
      return { message: "Aucune initialisation à annuler.", regleCreee: null };
    },
    async synchroniser() {
      emettre({ type: "boite.modifiee" });
      return { message: "Aperçu : rien n'est synchronisé ici. Dans l'application, Cockpit prend les mails enregistrés par la macro Outlook, refait les propositions et range ce qui est sûr.", recus: 0, illisibles: 0, reclasses: 0, ranges: 0, aValider: 7 };
    },
    async etatOutlook() {
      return { dossier: "C:\\Users\\vous\\Cockpit\\Dépôt", enAttente: 0, illisibles: 0, dernierRecu: "2026-12-02T09:41", macroDetectee: true };
    },
    async preparerDepot() {
      const noms = actifs().map((p) => p.nom);
      return { dossier: "C:\\Users\\vous\\Cockpit\\Dépôt", projets: noms, message: `${noms.length} dossiers prêts (aperçu : rien n'est créé ici).` };
    },
    async ouvrirDepot() {
      return { dossier: "C:\\Users\\vous\\Cockpit\\Dépôt" };
    },
    async macroOutlook() {
      return { texte: "' Aperçu : la macro réelle est fournie par l'application.\r\nOption Explicit\r\nPrivate Sub Application_Startup()\r\nEnd Sub" };
    },
    async enregistrerMacro() {
      return { chemin: "C:\\Users\\vous\\Documents\\Cockpit\\CockpitOutlook.bas.txt", message: "Aperçu : macro non écrite ici." };
    },
    async sauvegardes() {
      return { sauvegardes: [{ nom: "20261202-0905", libelle: "Sauvegarde du 02/12/2026 à 09:05", tailleMo: 4 }, { nom: "20261201-0900", libelle: "Sauvegarde du 01/12/2026 à 09:00", tailleMo: 4 }], restaurationProgrammee: false };
    },
    async restaurerSauvegarde() {
      return { message: "Aperçu : rien n'est restauré ici. Dans l'application, la restauration est faite à la prochaine ouverture de Cockpit." };
    },
    async annulerRestauration() {},
    async exporterFichier(nom) {
      return { chemin: `C:\\Users\\vous\\Documents\\Cockpit\\${nom}`, message: `Aperçu : export non écrit. Dans l'application, il est enregistré dans Documents\\Cockpit\\${nom}.` };
    },
    async rangerSurs() {
      const aRanger = BOITE.filter((b) => !traites.includes(b.element.id) && estSur(b));
      for (const b of aRanger) { traites.push(b.element.id); rangesAuto.push(b.element.id); }
      emettre({ type: "boite.modifiee" });
      const n = aRanger.length;
      return {
        ranges: n,
        message: n === 0
          ? "Aucun mail à ranger automatiquement : l'objet doit contenir le nom du projet entre crochets, par exemple [ACF]."
          : `${n} ${accord(n, "mail rangé", "mails rangés")} (aperçu). Les archives sont rangées sans action ; chaque mail est retrouvable dans la fiche de son projet.`,
      };
    },
    async annulerRangementAuto(): Promise<ResultatTraitement> {
      const n = rangesAuto.length;
      for (const id of rangesAuto.splice(0)) traites.splice(traites.indexOf(id), 1);
      emettre({ type: "boite.modifiee" });
      return { message: n === 0 ? "Aucun rangement automatique à annuler." : `${n} ${accord(n, "mail remis", "mails remis")} dans la boîte d'entrée.`, regleCreee: null };
    },
    async importerFichiers(fichiers) {
      const apercu = "Aperçu : les fichiers ne sont pas analysés ici. Dans l'application, ils sont lus sur votre poste, sans envoi sur Internet.";
      return { message: `${fichiers.length} fichier${fichiers.length > 1 ? "s" : ""} reçu${fichiers.length > 1 ? "s" : ""}. ${apercu}`, erreurs: [] };
    },
    async choisirArchive() {
      return { chemin: "C:\\Mails\\archive-exemple.pst", nom: "archive-exemple.pst" };
    },
    async analyserArchive(): Promise<ApercuArchive> {
      return {
        nomFichier: "archive-exemple.pst", taille: 412_000_000, totalMessages: 2390,
        dossiers: [
          { chemin: "Boîte de réception", nom: "Boîte de réception", profondeur: 0, messages: 120 },
          { chemin: "Boîte de réception/ACF", nom: "ACF", profondeur: 1, messages: 940 },
          { chemin: "Boîte de réception/RSF", nom: "RSF", profondeur: 1, messages: 760 },
          { chemin: "Boîte de réception/IECD", nom: "IECD", profondeur: 1, messages: 410 },
          { chemin: "Éléments envoyés", nom: "Éléments envoyés", profondeur: 0, messages: 160 },
          { chemin: "Éléments supprimés", nom: "Éléments supprimés", profondeur: 0, messages: 0 },
        ],
      };
    },
    async importerArchive() {
      emettre({ type: "import.progression", fait: 50, total: 100 });
      return { message: "Aperçu : l'archive n'est pas lue ici. Dans l'application, elle est lue sur votre poste, sans envoi sur Internet.", erreurs: [], nouveaux: 0, doublons: 0 };
    },
    async importerTexte() {
      return { message: "Texte reçu. Aperçu : les fichiers ne sont pas analysés ici. Dans l'application, ils sont lus sur votre poste, sans envoi sur Internet.", erreurs: [] };
    },
    async validerElement(id, projetId): Promise<ResultatTraitement> {
      const b = BOITE.find((x) => x.element.id === id)!;
      traites.push(id);
      emettre({ type: "boite.modifiee" });
      const n = b.element.actions.length;
      const corrige = b.element.projetPropose !== projetId && b.adresse;
      return {
        message: `Classé dans ${nomProjet(projetId)} · ${n} ${accord(n, "action ajoutée", "actions ajoutées")}.`,
        regleCreee: corrige ? `Règle créée : ${b.adresse} sera proposé pour « ${nomProjet(projetId)} ». Vous pourrez la modifier.` : null,
      };
    },
    async ignorerElement(id) {
      traites.push(id);
      emettre({ type: "boite.modifiee" });
      return { message: "Élément ignoré. Il reste dans l'historique d'import pendant 30 jours.", regleCreee: null };
    },
    async annulerDernierClassement() {
      if (!traites.pop()) return null;
      emettre({ type: "boite.modifiee" });
      return { message: "Classement annulé : l'élément est de retour dans la boîte d'entrée.", regleCreee: null };
    },

    // ---------- Saisie ----------
    async fiche(projetId): Promise<FicheProjet> {
      const p = projetExistant(projetId);
      return attendre({
        id: p.id, nom: p.nom, clientId: p.clientId, methode: p.methode, mode: p.mode, modules: p.modules, statut: p.statut, budgetInitial: p.budgetInitial,
        motsCles: p.motsCles, lienClaude: p.lienClaude,
        seuils: { seuilAlerte: p.seuilAlerte, seuilCritique: p.seuilCritique, joursEcheanceProche: p.joursEcheanceProche, tachesEnRetard: p.tachesEnRetard },
        resume: resume(p),
        jalons: jalons.filter((j) => j.projetId === p.id).sort((a, b) => a.date.localeCompare(b.date)).map(({ projetId: _, ...j }) => completer(j)),
        tests: tests.filter((t) => t.projetId === p.id).sort((a, b) => Number(a.statut === "ok") - Number(b.statut === "ok") || a.titre.localeCompare(b.titre, "fr"))
          .map(({ projetId: _, ...t }) => ({ ...t, livraison: jalons.find((j) => j.id === t.livraisonId)?.libelle ?? null, suivants: SUIVANTS_TEST[t.statut] })),
        lots: lots.filter((l) => l.projetId === p.id).sort((a, b) => a.libelle.localeCompare(b.libelle, "fr")).map(({ projetId: _, ...l }) => l),
        avenants: avenants.filter((a) => a.projetId === p.id).map(({ projetId: _, ...a }) => a),
        taches: taches.filter((t) => t.projetId === p.id)
          .map((t) => ({ id: t.id, titre: t.titre, echeance: t.echeance, priorite: t.priorite, faite: t.faite || faites.has(t.id), reference: t.reference, statut: t.statut, module: t.module }))
          .sort((a, b) => Number(a.faite) - Number(b.faite) || (a.echeance ?? "9999").localeCompare(b.echeance ?? "9999")),
        echanges: resume(p).echanges,
      });
    },
    async livraisons(): Promise<LivraisonAVenir[]> {
      return attendre(jalons.map((j) => ({ j, c: completer(j) })).filter(({ j, c }) => estLivrable(j.libelle, j.type) && !j.atteint && !c.etatLivraison.startsWith("termin"))
        .sort((a, b) => a.j.date.localeCompare(b.j.date)).map(({ j, c }) => {
          const p = projets.find((x) => x.id === j.projetId)!;
          const prep = preparation(tests.filter((t) => t.livraisonId === j.id).map((t) => t.statut));
          return {
            jalonId: j.id, projetId: j.projetId, projet: p.nom, libelle: j.libelle, date: j.date, typePv: typeDePv(j.libelle, j.type, j.typePvChoisi),
            testsPrevus: prep.prevus, testsOk: prep.ok, testsKo: prep.ko, jauge: prep.jauge, pretLe: j.pretLe, forcageMotif: j.forcageMotif, obstaclePret: c.obstaclePret,
            enRetard: j.date < AUJOURDHUI,
            brouillon: `Bonjour,\n\nLa livraison « ${j.libelle} » (${p.nom}) est disponible${prep.prevus ? ` : ${prep.ok} tests de recette sur ${prep.prevus} sont validés.${j.forcageMotif ? ` Point d'attention : ${j.forcageMotif}.` : ""}` : "."}\n\nCordialement,\n${reglages.nom}`,
          };
        }));
    },
    async referentiel(): Promise<Referentiel> {
      return attendre({
        projets: projets.map((p) => ({ id: p.id, nom: p.nom, client: clients.find((c) => c.id === p.clientId)?.nom ?? "", statut: p.statut, mode: p.mode }))
          .sort((a, b) => a.statut.localeCompare(b.statut) || a.nom.localeCompare(b.nom, "fr")),
        clients: clients.map((c) => ({ ...c, projets: projets.filter((p) => p.clientId === c.id).length })).sort((a, b) => a.nom.localeCompare(b.nom, "fr")),
        regles: regles.map((r) => ({ ...r, projet: nomProjet(r.projetId), libelle: `Expéditeur ${r.valeur} → « ${nomProjet(r.projetId)} »` })),
        imports: imports.map((i) => ({ ...i })),
        reglages: { ...reglages, absences: absences.map((a) => ({ ...a })) },
        methodes: [
          { nom: "Libre", disponible: true, precision: "" },
          { nom: "Kanban", disponible: false, precision: "Disponible en phase 2" },
          { nom: "Cycle en V", disponible: false, precision: "Disponible en phase 2" },
          { nom: "Agile", disponible: false, precision: "Disponible en phase 2" },
        ],
      });
    },
    async rechercher(texte) {
      const mots = normaliser(texte).split(/\s+/).filter(Boolean);
      if (!mots.length) return [];
      return projets.flatMap((p) => (p.source?.echanges ?? [])
        .filter((e) => mots.every((m) => normaliser(`${e.objet} ${e.contact}`).includes(m)))
        .map((e, i) => ({ id: `${p.id}-e${i}`, projetId: p.id, projet: p.nom, titre: e.objet, extrait: `${e.sens} · ${e.contact}`, date: e.date })));
    },
    async executer(commande: Commande): Promise<ResultatSaisie> {
      switch (commande.type) {
        case "projet.enregistrer": {
          const s = commande.saisie;
          const nom = requis(s.nom, "nom", "Le nom du projet est vide. Saisir un nom, par exemple « Portail Fournisseurs ».");
          if (!clients.some((c) => c.id === s.clientId)) throw new ErreurSaisie("Choisir le client du projet, ou créer le client d'abord dans Réglages, Clients.", "clientId");
          if (projets.some((p) => p.id !== s.id && normaliser(p.nom) === normaliser(nom))) throw new ErreurSaisie(`Un projet s'appelle déjà « ${nom} ». Choisir un autre nom.`, "nom");
          if (s.seuilCritique <= s.seuilAlerte) throw new ErreurSaisie("Le seuil critique doit être supérieur au seuil d'alerte (par défaut 85 % et 100 %).", "seuilCritique");
          if (s.lienClaude && !/^https:\/\//.test(s.lienClaude)) throw new ErreurSaisie("Le lien vers le projet Claude doit être une adresse https://. Le copier depuis la barre d'adresse de Claude.", "lienClaude");
          const modules: string[] = [];
          for (const m of s.modules.map((x) => x.trim()).filter(Boolean)) if (!modules.some((x) => normaliser(x) === normaliser(m))) modules.push(m);
          const existant = projets.find((p) => p.id === s.id);
          for (const retire of existant?.modules.filter((m) => !modules.some((x) => normaliser(x) === normaliser(m))) ?? []) {
            const n = [...jalons, ...lots, ...taches].filter((e) => e.projetId === existant!.id && e.module === retire).length;
            if (n) throw new ErreurSaisie(`Le module « ${retire} » est utilisé par ${n} ${accord(n, "élément", "éléments")} (jalons, lots, tâches). Les rattacher à un autre module avant de le retirer.`, "modules");
          }
          const donnees = { nom, clientId: s.clientId, methode: s.methode, mode: s.mode, modules, statut: s.statut, budgetInitial: s.budgetInitial, motsCles: s.motsCles.filter((m) => m.trim()), lienClaude: s.lienClaude || null, seuilAlerte: s.seuilAlerte, seuilCritique: s.seuilCritique, joursEcheanceProche: s.joursEcheanceProche, tachesEnRetard: s.tachesEnRetard };
          if (existant) Object.assign(existant, donnees);
          else projets.push({ id: nouvelId("p"), source: null, ...donnees });
          const id = existant?.id ?? projets.at(-1)!.id;
          modifie(id);
          return ok(existant ? `Projet « ${nom} » enregistré.` : `Projet « ${nom} » créé.`, id);
        }
        case "client.enregistrer": {
          const s = commande.saisie;
          const nom = requis(s.nom, "nom", "Le nom du client est vide. Saisir le nom de l'entreprise cliente.");
          const domaines = s.domaines.map((d) => d.trim().toLowerCase().replace(/^.*@/, "")).filter(Boolean);
          const invalide = domaines.find((d) => !/^[a-z0-9-]+(\.[a-z0-9-]+)+$/.test(d));
          if (invalide) throw new ErreurSaisie(`« ${invalide} » n'est pas un domaine de messagerie. Saisir la partie après @, par exemple « cordier-logistique.fr ».`, "domaines");
          const existant = clients.find((c) => c.id === s.id);
          const donnees = { nom, domaines: [...new Set(domaines)], poids: s.poids, delaiRelance: s.delaiRelance };
          if (existant) Object.assign(existant, donnees);
          else clients.push({ id: nouvelId("c"), projets: 0, ...donnees });
          modifie(null);
          return ok(existant ? `Client « ${nom} » enregistré.` : `Client « ${nom} » créé.`, existant?.id ?? clients.at(-1)!.id);
        }
        case "jalon.enregistrer": {
          const s = commande.saisie;
          projetExistant(s.projetId);
          const libelle = requis(s.libelle, "libelle", "Le libellé du jalon est vide. Saisir par exemple « Comité de pilotage » ou « Livraison lot 2 ».");
          if (!s.date) throw new ErreurSaisie("Choisir la date du jalon.", "date");
          if (!s.confirmerJourNonOuvre && !s.atteint) {
            const avertissement = jourNonOuvre(s.date);
            if (avertissement) return avertissement;
          }
          if (s.devisId && avenants.find((a) => a.id === s.devisId)?.projetId !== s.projetId) throw new ErreurSaisie("Ce devis n'existe plus ou appartient à un autre projet. Choisir un devis de ce projet, ou aucun.", "devisId");
          const existant = jalons.find((j) => j.id === s.id);
          const donnees = {
            projetId: s.projetId, libelle, date: s.date, type: s.type, atteint: s.atteint, module: moduleDe(s.projetId, s.module),
            typePvChoisi: s.typePv, devisId: s.devisId, sansPv: s.sansPv, facturable: s.facturable,
          };
          if (existant) Object.assign(existant, donnees);
          else jalons.push({ id: nouvelId("j"), ...donnees, livrable: false, typePv: null, devisLibelle: null, pvEnvoyeLe: null, pvSigneLe: null, pvNumero: null, facturationDemandeeLe: null, etatLivraison: "non-concernee", testsPrevus: 0, testsOk: 0, testsKo: 0, pretLe: null, forcageMotif: null, obstaclePret: null });
          modifie(s.projetId);
          const livraison = s.type === "livraison";
          return ok(`${livraison ? "MEP" : "Jalon"} « ${libelle} » enregistré${livraison ? "e" : ""} au ${jourLong(s.date)}.`, existant?.id ?? jalons.at(-1)!.id);
        }
        case "test.enregistrer": {
          const s = commande.saisie;
          projetExistant(s.projetId);
          const titre = requis(s.titre, "titre", "Le titre du test est vide. Saisir par exemple « Export des engagements PIFI multi-bailleurs ».");
          if (s.livraisonId && jalons.find((j) => j.id === s.livraisonId)?.projetId !== s.projetId) throw new ErreurSaisie("Cette livraison n'existe plus ou appartient à un autre projet. Choisir une livraison de ce projet.", "livraisonId");
          const existant = tests.find((t) => t.id === s.id);
          const donnees = { projetId: s.projetId, livraisonId: s.livraisonId, titre, scenario: s.scenario.trim(), resultatAttendu: s.resultatAttendu.trim(), resultatObtenu: s.resultatObtenu.trim(), exigence: s.exigence?.trim() || null, versionTestee: s.versionTestee?.trim() || null, majLe: AUJOURDHUI };
          if (existant) Object.assign(existant, donnees);
          else tests.push({ id: nouvelId("te"), statut: "a-preparer", livraison: null, tacheCorrectionId: null, suivants: [], ...donnees });
          modifie(s.projetId);
          return ok(`Test « ${titre} » ${existant ? "enregistré" : "ajouté"}.`, existant?.id ?? tests.at(-1)!.id);
        }
        case "test.statut": {
          const s = commande.saisie;
          const t = tests.find((x) => x.id === s.testId);
          if (!t) throw new ErreurSaisie("Ce test n'existe plus. Actualiser la fiche du projet.");
          if (!transitionAutorisee(t.statut, s.statut)) throw new ErreurSaisie(refusTransition(t.statut, s.statut), "statut");
          let message = `Test « ${t.titre} » : ${LIBELLE_STATUT_TEST[s.statut]}.`;
          if (s.statut === "ko" && t.statut !== "ko") {
            const id = nouvelId("t");
            taches.push({ id, projetId: t.projetId, titre: `Corriger : ${t.titre}`, type: "Tâche", echeance: null, priorite: "haute", faite: false, reference: null, statut: null, module: null });
            Object.assign(t, { tacheCorrectionId: id });
            message += " Une tâche de correction est créée ; une fois faite, le test passera en revalidation.";
          }
          Object.assign(t, { statut: s.statut, resultatObtenu: s.resultatObtenu?.trim() || t.resultatObtenu, versionTestee: s.versionTestee?.trim() || t.versionTestee, majLe: AUJOURDHUI });
          modifie(t.projetId);
          return ok(message, t.id);
        }
        case "livraison.prete": {
          const s = commande.saisie;
          const j = jalons.find((x) => x.id === s.jalonId);
          if (!j) throw new ErreurSaisie("Cette livraison n'existe plus. Actualiser la fiche du projet.");
          if (s.annuler) { Object.assign(j, { pretLe: null, forcageMotif: null }); modifie(j.projetId); return ok(`« ${j.libelle} » n'est plus déclarée prête.`, j.id); }
          const obst = obstacle(preparation(tests.filter((t) => t.livraisonId === j.id).map((t) => t.statut)), j.libelle);
          let motif: string | null = null;
          if (obst) {
            if (!s.forcer) throw new ErreurSaisie(obst, "livraison");
            motif = (s.motif ?? "").trim();
            if (!motif) throw new ErreurSaisie("Indiquer le motif du forçage : il est consigné avec la livraison (par exemple « accord du client pour livrer avec l'anomalie 4512 »).", "motif");
          }
          Object.assign(j, { pretLe: AUJOURDHUI, forcageMotif: motif });
          modifie(j.projetId);
          return ok(motif ? `« ${j.libelle} » déclarée prête par forçage. Motif consigné : ${motif}` : `« ${j.libelle} » est prête : tous ses tests sont OK.`, j.id);
        }
        case "livraison.avancer": {
          const s = commande.saisie;
          const j = jalons.find((x) => x.id === s.jalonId);
          if (!j) throw new ErreurSaisie("Cette livraison n'existe plus. Actualiser la fiche du projet.");
          if (!completer(j).livrable) throw new ErreurSaisie(`« ${j.libelle} » n'appelle pas de PV. Modifier le jalon pour changer ce choix.`);
          const quand = s.date ?? AUJOURDHUI;
          const pv = libellePv(typeDePv(j.libelle, j.type, j.typePvChoisi));
          const qui = reglages.nomFacturation || "la facturation";
          let message: string;
          switch (s.etape) {
            case "pv-envoye":
              Object.assign(j, { pvEnvoyeLe: quand });
              message = `${pv} envoyé le ${jourLong(quand)} : une attente de signature est ouverte, elle sera relancée.`;
              break;
            case "pv-signe":
              Object.assign(j, { pvSigneLe: quand, pvEnvoyeLe: j.pvEnvoyeLe ?? quand, pvNumero: s.numero?.trim() || j.pvNumero });
              message = j.facturable ? `${pv} signé le ${jourLong(quand)}. Il reste à dire à ${qui} de facturer.` : `${pv} signé le ${jourLong(quand)}.`;
              break;
            case "facturation-demandee":
              if (!j.pvSigneLe) throw new ErreurSaisie(`Le ${pv} de « ${j.libelle} » n'est pas encore signé. Marquer d'abord le PV comme signé.`);
              Object.assign(j, { facturationDemandeeLe: quand });
              message = `Facturation demandée à ${qui} le ${jourLong(quand)}.`;
              break;
            default:
              if (j.facturationDemandeeLe) { Object.assign(j, { facturationDemandeeLe: null }); message = "Facturation de nouveau à demander."; }
              else if (j.pvSigneLe) { Object.assign(j, { pvSigneLe: null, pvNumero: null }); message = `${pv} de nouveau en attente de signature.`; }
              else if (j.pvEnvoyeLe) { Object.assign(j, { pvEnvoyeLe: null }); message = `${pv} de nouveau à envoyer.`; }
              else throw new ErreurSaisie("Rien à annuler : aucune étape du PV n'a été enregistrée.");
          }
          modifie(j.projetId);
          return ok(message, j.id);
        }
        case "lot.enregistrer": {
          const s = commande.saisie;
          projetExistant(s.projetId);
          const libelle = requis(s.libelle, "libelle", "Le libellé est vide. Saisir par exemple « Lot d'évolutions 12 » ou « Spécifications ».");
          for (const [champ, valeur, nom] of [["prevu", s.prevu, "Le prévu"], ["consomme", s.consomme, "Le consommé"], ["resteAFaire", s.resteAFaire, "Le reste à faire"]] as const) {
            if (valeur < 0) throw new ErreurSaisie(`${nom} ne peut pas être négatif. Saisir un nombre de jours, 0 compris.`, champ);
          }
          if (lots.some((l) => l.projetId === s.projetId && l.id !== s.id && normaliser(l.libelle) === normaliser(libelle))) {
            throw new ErreurSaisie(`Une ligne « ${libelle} » existe déjà dans ce projet. La modifier, ou choisir un autre libellé.`, "libelle");
          }
          const existant = lots.find((l) => l.id === s.id);
          const donnees = { projetId: s.projetId, libelle, prevu: s.prevu, consomme: s.consomme, resteAFaire: s.resteAFaire, majLe: AUJOURDHUI, module: moduleDe(s.projetId, s.module), etape: s.etape ?? existant?.etape ?? ("signe" as const), etiquette: s.etiquette?.trim() || null };
          if (existant) Object.assign(existant, donnees);
          else lots.push({ id: nouvelId("l"), ticketsOuverts: 0, ...donnees });
          modifie(s.projetId);
          return ok(`« ${libelle} » enregistré : ${nombre(s.consomme)} j consommés sur ${nombre(s.prevu)} j.`, existant?.id ?? lots.at(-1)!.id);
        }
        case "avenant.enregistrer": {
          const s = commande.saisie;
          projetExistant(s.projetId);
          const nom = s.nature === "devis" ? "Devis" : "Avenant";
          const libelle = requis(s.libelle, "libelle", `Le libellé du ${nom.toLowerCase()} est vide. Saisir par exemple « Évolutions 2027 – suivi des formations ».`);
          if (s.jours <= 0) throw new ErreurSaisie(`Le nombre de jours du ${nom.toLowerCase()} doit être supérieur à zéro.`, "jours");
          const existant = avenants.find((a) => a.id === s.id);
          const numero = s.numero?.trim() || null;
          if (numero && avenants.some((a) => a.projetId === s.projetId && a.id !== s.id && a.numero?.toLowerCase() === numero.toLowerCase())) {
            throw new ErreurSaisie(`Le numéro « ${numero} » est déjà celui d'un autre devis de ce projet. Vérifier le numéro, ou modifier le devis existant.`, "numero");
          }
          const donnees = { projetId: s.projetId, libelle, jours: s.jours, signe: s.signe, nature: s.nature, numero, dateDevis: s.dateDevis, montantEuros: s.montantEuros };
          if (existant) Object.assign(existant, donnees);
          else avenants.push({ id: nouvelId("av"), ...donnees });
          modifie(s.projetId);
          return ok(`${nom} « ${libelle} » (${nombre(s.jours)} j) enregistré, ${s.signe ? "compté dans le budget prévu" : "non signé : pas encore compté dans le budget prévu"}.`, existant?.id ?? avenants.at(-1)!.id);
        }
        case "tache.enregistrer": {
          const s = commande.saisie;
          const titre = requis(s.titre, "titre", "Le titre est vide. Saisir quelques mots pour décrire la tâche.");
          if (s.projetId) projetExistant(s.projetId);
          if (!s.confirmerJourNonOuvre && !s.faite && s.echeance) {
            const avertissement = jourNonOuvre(s.echeance);
            if (avertissement) return avertissement;
          }
          const existante = taches.find((t) => t.id === s.id);
          const donnees = { projetId: s.projetId, titre, echeance: s.echeance, priorite: s.priorite, faite: s.faite, module: s.projetId ? moduleDe(s.projetId, s.module) : null };
          if (existante) Object.assign(existante, donnees);
          else taches.push({ id: nouvelId("t"), type: "Tâche", reference: null, statut: null, ...donnees });
          if (s.faite) faites.add(existante?.id ?? taches.at(-1)!.id);
          else faites.delete(existante?.id ?? "");
          modifie(s.projetId);
          return ok(existante ? `Tâche « ${titre} » enregistrée.` : `Tâche « ${titre} » créée.`, existante?.id ?? taches.at(-1)!.id);
        }
        case "reglages.enregistrer": {
          const s = commande.saisie;
          const adresses = s.adresses.map((a) => a.trim().toLowerCase()).filter(Boolean);
          const invalide = adresses.find((a) => !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(a));
          if (invalide) throw new ErreurSaisie(`« ${invalide} » n'est pas une adresse de messagerie complète. Saisir par exemple « prenom.nom@entreprise.fr ».`, "adresses");
          Object.assign(reglages, { nom: s.nom.trim(), adresses: [...new Set(adresses)], lundiPentecoteTravaille: s.lundiPentecoteTravaille, feriesAlsaceMoselle: s.feriesAlsaceMoselle, nomFacturation: s.nomFacturation.trim(), rangementAuto: s.rangementAuto, ignorerReponsesAutomatiques: s.ignorerReponsesAutomatiques });
          modifie(null);
          return ok("Réglages enregistrés.");
        }
        case "absence.enregistrer": {
          const s = commande.saisie;
          if (!s.debut || !s.fin) throw new ErreurSaisie("Choisir les dates de début et de fin.", s.debut ? "fin" : "debut");
          if (s.fin < s.debut) throw new ErreurSaisie(`La période d'absence se termine le ${s.fin.split("-").reverse().join("/")}, avant son début le ${s.debut.split("-").reverse().join("/")}. Corriger la date de fin.`, "fin");
          let jours = 0;
          for (let d = s.debut; d <= s.fin; d = decaler(d, 1)) {
            if (date(d).getUTCDay() % 6 !== 0 && !FERIES_DEMO.has(d)) jours += (d === s.debut && s.debutApresMidi) || (d === s.fin && s.finMidi) ? 0.5 : 1;
          }
          const nom = s.type === "conge" ? "Congé" : s.type === "rtt" ? "RTT" : "Absence";
          const periode = s.debut === s.fin ? `le ${jm(s.debut)}${s.debutApresMidi ? " après-midi" : s.finMidi ? " matin" : ""}` : `du ${jm(s.debut)}${s.debutApresMidi ? " après-midi" : ""} au ${jm(s.fin)}${s.finMidi ? " midi" : ""}`;
          const libelle = `${nom} ${periode} (${nombre(jours)} ${accord(jours, "jour ouvré", "jours ouvrés")})`;
          const existante = absences.find((a) => a.id === s.id);
          const donnees = { debut: s.debut, fin: s.fin, type: s.type, debutApresMidi: s.debutApresMidi, finMidi: s.finMidi, libelle };
          if (existante) Object.assign(existante, donnees);
          else absences.push({ id: nouvelId("ab"), ...donnees });
          absences.sort((a, b) => a.debut.localeCompare(b.debut));
          modifie(null);
          return ok(`${nom} du ${jourLong(s.debut)} au ${jourLong(s.fin)} enregistré : ${nombre(jours)} ${accord(jours, "jour ouvré", "jours ouvrés")} d'absence.`, existante?.id ?? absences.at(-1)!.id);
        }
        case "regle.modifier": {
          const regle = regles.find((r) => r.id === commande.id);
          if (!regle) throw new ErreurSaisie("Cette règle n'existe plus. Actualiser la liste des règles.");
          regle.projetId = projetExistant(commande.projetId).id;
          modifie(null);
          return ok(`Règle modifiée : ${regle.valeur} sera proposé pour « ${nomProjet(regle.projetId)} ».`);
        }
        case "supprimer": {
          const id = commande.id;
          switch (commande.entite) {
            case "projet": return retirer(projets, id, (p) => `Projet « ${p.nom} » supprimé. Il reste récupérable pendant 30 jours.`, (p) => p.id);
            case "client": {
              const c = clients.find((x) => x.id === id);
              const n = projets.filter((p) => p.clientId === id).length;
              if (c && n) throw new ErreurSaisie(`« ${c.nom} » a ${n} ${accord(n, "projet", "projets")}. Rattacher ces projets à un autre client avant de supprimer celui-ci.`);
              return retirer(clients, id, (x) => `Client « ${x.nom} » supprimé.`, () => null);
            }
            case "test": return retirer(tests, id, (t) => `Test « ${t.titre} » supprimé.`, (t) => t.projetId);
            case "jalon": return retirer(jalons, id, (j) => `« ${j.libelle} » supprimé.`, (j) => j.projetId);
            case "lot": return retirer(lots, id, (l) => `« ${l.libelle} » supprimé.`, (l) => l.projetId);
            case "avenant": return retirer(avenants, id, (a) => `${a.nature === "devis" ? "Devis" : "Avenant"} « ${a.libelle} » supprimé.`, (a) => a.projetId);
            case "tache": return retirer(taches, id, (t) => `Tâche « ${t.titre} » supprimée.`, (t) => t.projetId);
            case "absence": return retirer(absences, id, (a) => `${a.type === "conge" ? "Congé" : a.type === "rtt" ? "RTT" : "Absence"} du ${jourLong(a.debut)} supprimé.`, () => null);
            case "regle": return retirer(regles, id, (r) => `Règle « ${r.valeur} » supprimée.`, () => null);
          }
          break;
        }
        case "restaurer": {
          corbeille.get(commande.id)?.();
          corbeille.delete(commande.id);
          modifie(null);
          return ok("Suppression annulée.", commande.id);
        }
        case "import.annuler": {
          const i = imports.find((x) => x.id === commande.id);
          if (!i?.annulable) throw new ErreurSaisie("Cet import date de plus de 30 jours : il ne peut plus être annulé en bloc. Supprimer les éléments concernés un par un depuis leur projet.");
          Object.assign(i, { annule: true, annulable: false });
          modifie(null);
          return ok("Import annulé : ses éléments sont retirés. Les fichiers pourront être réimportés.");
        }
      }
      throw new ErreurSaisie("Cette action n'est pas disponible dans l'aperçu.");
    },
    abonner(ecouteur) {
      ecouteurs.add(ecouteur);
      return () => ecouteurs.delete(ecouteur);
    },
  };
}
