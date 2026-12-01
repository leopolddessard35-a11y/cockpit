import { readFileSync } from "node:fs";
import { resolve } from "node:path";

const css = readFileSync(resolve(__dirname, "../styles/app.css"), "utf8");
const jetons = readFileSync(resolve(__dirname, "../styles/tokens.css"), "utf8");

/** Règles du CDC §10 vérifiées automatiquement sur la feuille de style. */
describe("Règles visuelles", () => {
  it("n'utilise aucune couleur en dur : tout passe par tokens.css", () => {
    expect(css.match(/#[0-9a-fA-F]{3,8}\b/g) ?? []).toEqual([]);
  });

  it("réserve le vert, l'orange et le rouge à l'état de santé", () => {
    const usages = css.split("\n").filter((l) => /var\(--(ok|warn|bad)/.test(l));
    expect(usages.length).toBeGreaterThan(0);
    usages.forEach((l) => expect(l).toMatch(/^\.h-(ok|warn|bad)\{/));
  });

  it("définit chaque jeton du thème sombre aussi en thème clair", () => {
    const clair = jetons.slice(0, jetons.indexOf("@media (prefers-color-scheme: dark)"));
    const sombre = jetons.slice(jetons.indexOf(':root[data-theme="dark"]'));
    const noms = (bloc: string) => new Set([...bloc.matchAll(/(--[a-z0-9-]+):/g)].map((m) => m[1]));
    noms(sombre).forEach((n) => expect(noms(clair)).toContain(n));
  });

  it("réduit les animations si l'utilisateur les a désactivées", () => {
    expect(css).toContain("prefers-reduced-motion");
  });
});
