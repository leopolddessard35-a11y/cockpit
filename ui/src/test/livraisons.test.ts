import { estLivrable, etatLivraison, typeDePv } from "../livraisons";

/** Même table de cas que les tests de Cockpit.Domain.Livraisons : le pont de démonstration doit penser comme l'hôte. */
describe("Règles de livraison (miroir du domaine)", () => {
  it.each([
    ["Livraison lot 2", true], ["Livraison de la reprise des contrats (lot 2)", true], ["LIVRAISON DEV", true], ["Version 1.3 à livrer", true],
    ["Version 1.3 a livrer en recette", true], ["Livrer le correctif", true], ["COPIL trimestriel", false], ["Formation des administrateurs", false],
    ["Livré en recette", false], ["PV de recette AMS 2026-2", false], ["Procès-verbal de livraison", false],
  ])("reconnaît « %s » : %s", (libelle, attendu) => {
    expect(estLivrable(libelle, "jalon")).toBe(attendu);
  });

  it("une MEP est toujours une livraison, un jalon typé jalon sans le mot non", () => {
    expect(estLivrable("MEP du correctif", "livraison")).toBe(true);
    expect(estLivrable("MEP du correctif", "jalon")).toBe(false);
  });

  it.each([
    ["Livraison en recette du lot 2", "jalon", "recette"], ["Recette du lot d'évolutions", "livraison", "recette"], ["MEP PIFI – lot 2026-2", "livraison", "mep"],
    ["Livraison en production", "jalon", "mep"], ["Mise en production 2027-1", "jalon", "mep"], ["Livraison lot 2", "jalon", "recette"],
  ] as const)("type de PV de « %s »", (libelle, type, attendu) => {
    expect(typeDePv(libelle, type, null)).toBe(attendu);
    expect(typeDePv(libelle, type, "mep")).toBe("mep");
  });

  it("suit la livraison de la date prévue à la facturation", () => {
    const base = { libelle: "Livraison lot 2", type: "jalon", date: "2026-12-04", atteint: false, sansPv: false, facturable: true, pvEnvoyeLe: null, pvSigneLe: null, facturationDemandeeLe: null } as const;
    expect(etatLivraison(base, "2026-12-02")).toBe("a-venir");
    expect(etatLivraison({ ...base, date: "2026-12-01" }, "2026-12-02")).toBe("pv-a-emettre");
    expect(etatLivraison({ ...base, date: "2026-12-01", pvEnvoyeLe: "2026-12-02" }, "2026-12-02")).toBe("pv-attendu");
    expect(etatLivraison({ ...base, date: "2026-12-01", pvSigneLe: "2026-12-02" }, "2026-12-02")).toBe("facturation");
    expect(etatLivraison({ ...base, date: "2026-12-01", pvSigneLe: "2026-12-02", facturationDemandeeLe: "2026-12-02" }, "2026-12-02")).toBe("terminee");
    expect(etatLivraison({ ...base, sansPv: true }, "2026-12-02")).toBe("non-concernee");
  });
});
