import { creerPontWebView2 } from "../pont/pontWebView2";

function canalFactice() {
  let ecouteur: (e: { data: unknown }) => void = () => {};
  const envoyes: { id: number; methode: string; parametres: Record<string, unknown> }[] = [];
  return {
    envoyes,
    canal: {
      postMessage: (m: unknown) => envoyes.push(m as (typeof envoyes)[number]),
      addEventListener: (_: "message", f: (e: { data: unknown }) => void) => (ecouteur = f),
    },
    recevoir: (data: unknown) => ecouteur({ data }),
  };
}

describe("Pont WebView2", () => {
  it("envoie une requête numérotée et résout avec la réponse correspondante", async () => {
    const f = canalFactice();
    const pont = creerPontWebView2(f.canal);
    const promesse = pont.reporterRelance("r1", 3);
    expect(f.envoyes[0]).toEqual({ id: 1, methode: "reporterRelance", parametres: { id: "r1", joursOuvres: 3 } });
    f.recevoir(JSON.stringify({ id: 1, resultat: { reprise: "2026-12-04" } }));
    await expect(promesse).resolves.toEqual({ reprise: "2026-12-04" });
  });

  it("rejette avec le message d'erreur de l'hôte", async () => {
    const f = canalFactice();
    const pont = creerPontWebView2(f.canal);
    const promesse = pont.instantane();
    f.recevoir({ id: 1, erreur: "La base Cockpit n'a pas pu être ouverte." });
    await expect(promesse).rejects.toThrow("La base Cockpit n'a pas pu être ouverte.");
  });

  it("relaie les événements du bus aux abonnés, jusqu'au désabonnement", () => {
    const f = canalFactice();
    const pont = creerPontWebView2(f.canal);
    const recus: string[] = [];
    const desabonner = pont.abonner((e) => recus.push(e.type));
    f.recevoir({ evenement: { type: "actions.modifiees" } });
    desabonner();
    f.recevoir({ evenement: { type: "relances.modifiees" } });
    expect(recus).toEqual(["actions.modifiees"]);
  });
});
