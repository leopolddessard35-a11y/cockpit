import { ErreurSaisie, type Commande, type Evenement, type FicheProjet, type Instantane, type LivraisonAVenir, type Pont, type Referentiel, type ResultatRecherche, type ResultatSaisie, type ResultatTraitement, type VueBoite } from "./contrat";

/**
 * Pont vers l'hôte .NET, par la messagerie de WebView2 (JSON-RPC simplifié).
 * Requête : { id, methode, parametres } ; réponse : { id, resultat } ou { id, erreur } ;
 * événement du bus : { evenement }.
 */

interface CanalWebView {
  postMessage(message: unknown): void;
  addEventListener(type: "message", ecouteur: (e: { data: unknown }) => void): void;
}

interface Reponse {
  id?: number;
  resultat?: unknown;
  erreur?: string;
  /** Champ concerné par une saisie refusée. */
  champ?: string;
  evenement?: Evenement;
}

export function canalWebView(): CanalWebView | null {
  const w = window as unknown as { chrome?: { webview?: CanalWebView } };
  return w.chrome?.webview ?? null;
}

export function creerPontWebView2(canal: CanalWebView): Pont {
  let suivant = 1;
  const enAttente = new Map<number, { resoudre: (v: unknown) => void; rejeter: (e: Error) => void }>();
  const ecouteurs = new Set<(e: Evenement) => void>();

  canal.addEventListener("message", ({ data }) => {
    const message = (typeof data === "string" ? JSON.parse(data) : data) as Reponse;
    if (message.evenement) {
      ecouteurs.forEach((f) => f(message.evenement!));
      return;
    }
    if (message.id === undefined) return;
    const attente = enAttente.get(message.id);
    if (!attente) return;
    enAttente.delete(message.id);
    if (message.erreur) attente.rejeter(message.champ !== undefined ? new ErreurSaisie(message.erreur, message.champ) : new Error(message.erreur));
    else attente.resoudre(message.resultat);
  });

  function appeler<T>(methode: string, parametres: Record<string, unknown> = {}): Promise<T> {
    const id = suivant++;
    return new Promise<T>((resoudre, rejeter) => {
      enAttente.set(id, { resoudre: resoudre as (v: unknown) => void, rejeter });
      canal.postMessage({ id, methode, parametres });
    });
  }

  return {
    source: "application",
    instantane: () => appeler<Instantane>("instantane"),
    marquerAction: (id, faite) => appeler<void>("marquerAction", { id, faite }),
    reporterRelance: (id, joursOuvres) => appeler("reporterRelance", { id, joursOuvres }),
    marquerRelanceRecue: (id) => appeler<void>("marquerRelanceRecue", { id }),
    annulerRelance: (id) => appeler<void>("annulerRelance", { id }),
    boite: (archives = false) => appeler<VueBoite>("boite", { archives }),
    importerFichiers: (fichiers) => appeler("importerFichiers", { fichiers }),
    choisirArchive: () => appeler<{ chemin: string; nom: string } | null>("choisirArchive"),
    analyserArchive: (chemin) => appeler("analyserArchive", { chemin }),
    importerArchive: (chemin, dossiers, depuis, total, options) => appeler("importerArchive", { chemin, dossiers, depuis, total, ...options }),
    analyserSuivi: (nom, contenuBase64, depuis) => appeler("analyserSuivi", { nom, contenuBase64, depuis }),
    initialiserSuivi: (depuis) => appeler("initialiserSuivi", { depuis }),
    annulerInitialisationSuivi: () => appeler<ResultatTraitement>("annulerInitialisationSuivi"),
    synchroniser: () => appeler("synchroniser"),
    etatOutlook: () => appeler("etatOutlook"),
    preparerDepot: () => appeler("preparerDepot"),
    ouvrirDepot: () => appeler("ouvrirDepot"),
    macroOutlook: () => appeler("macroOutlook"),
    enregistrerMacro: () => appeler("enregistrerMacro"),
    sauvegardes: () => appeler("sauvegardes"),
    restaurerSauvegarde: (nom) => appeler("restaurerSauvegarde", { nom }),
    annulerRestauration: () => appeler<void>("annulerRestauration"),
    exporterFichier: (nom, contenu) => appeler("exporterFichier", { nom, contenu }),
    rangerSurs: () => appeler("rangerSurs"),
    annulerRangementAuto: () => appeler<ResultatTraitement>("annulerRangementAuto"),
    importerTexte: (texte) => appeler("importerTexte", { texte }),
    validerElement: (id, projetId, attente) => appeler<ResultatTraitement>("validerElement", { id, projetId, attente }),
    ignorerElement: (id) => appeler<ResultatTraitement>("ignorerElement", { id }),
    annulerDernierClassement: () => appeler<ResultatTraitement | null>("annulerDernierClassement"),
    fiche: (projetId) => appeler<FicheProjet>("fiche", { projetId }),
    referentiel: () => appeler<Referentiel>("referentiel"),
    livraisons: () => appeler<LivraisonAVenir[]>("livraisons"),
    rechercher: (texte) => appeler<ResultatRecherche[]>("rechercher", { texte }),
    executer: (commande: Commande) => appeler<ResultatSaisie>("executer", { commande }),
    abonner(ecouteur) {
      ecouteurs.add(ecouteur);
      return () => ecouteurs.delete(ecouteur);
    },
  };
}
