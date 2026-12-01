import type { Evenement, Instantane, Pont, ResultatTraitement, VueBoite } from "./contrat";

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
    if (message.erreur) attente.rejeter(new Error(message.erreur));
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
    boite: () => appeler<VueBoite>("boite"),
    importerFichiers: (fichiers) => appeler("importerFichiers", { fichiers }),
    importerTexte: (texte) => appeler("importerTexte", { texte }),
    validerElement: (id, projetId, attente) => appeler<ResultatTraitement>("validerElement", { id, projetId, attente }),
    ignorerElement: (id) => appeler<ResultatTraitement>("ignorerElement", { id }),
    annulerDernierClassement: () => appeler<ResultatTraitement | null>("annulerDernierClassement"),
    abonner(ecouteur) {
      ecouteurs.add(ecouteur);
      return () => ecouteurs.delete(ecouteur);
    },
  };
}
