import { obstacle, preparation, refusTransition, transitionAutorisee } from "../recette";
import type { StatutTest } from "../pont/contrat";

/** Même table de cas que Cockpit.Domain.Tests.Recette : le pont de démonstration doit penser comme l'hôte. */
describe("Règles de recette (miroir du domaine)", () => {
  it.each([
    ["a-preparer", "pret"], ["pret", "en-cours"], ["en-cours", "ok"], ["en-cours", "ko"], ["ko", "revalidation"], ["revalidation", "ok"], ["revalidation", "ko"], ["ok", "en-cours"],
  ] as [StatutTest, StatutTest][])("autorise %s → %s", (de, vers) => expect(transitionAutorisee(de, vers)).toBe(true));

  it.each([
    ["a-preparer", "ok"], ["a-preparer", "ko"], ["pret", "ok"], ["ko", "ok"], ["ko", "en-cours"], ["ok", "ko"], ["ok", "revalidation"], ["revalidation", "en-cours"],
  ] as [StatutTest, StatutTest][])("refuse %s → %s avec un message", (de, vers) => {
    expect(transitionAutorisee(de, vers)).toBe(false);
    expect(refusTransition(de, vers)).not.toBe("");
  });

  it("calcule la jauge et le message d'obstacle comme l'hôte", () => {
    const p = preparation([...Array(14).fill("ok"), "ko", ...Array(3).fill("en-cours")]);
    expect(p.jauge).toBe("14 sur 18 tests OK");
    expect(obstacle(preparation(["ko", "ko", "pret"]), "Livraison lot 2"))
      .toBe("« Livraison lot 2 » ne peut pas être prête : 2 tests KO et 1 test non joué. Corriger et rejouer ces tests, ou forcer en indiquant un motif.");
    expect(obstacle(preparation([]), "x")).toBeNull();
  });
});
