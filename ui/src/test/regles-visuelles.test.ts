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

// ---------- Verre (macOS 27) : lisibilité et replis ----------

type Rgba = [number, number, number, number];

function jeton(bloc: string, nom: string): string {
  const m = bloc.match(new RegExp(`${nom}:\\s*([^;]+);`));
  if (!m) throw new Error(`Jeton ${nom} introuvable`);
  return m[1]!.trim();
}

function couleur(valeur: string): Rgba {
  const hex = valeur.match(/^#([0-9a-f]{6})$/i);
  if (hex) {
    const n = parseInt(hex[1]!, 16);
    return [(n >> 16) & 255, (n >> 8) & 255, n & 255, 1];
  }
  const rgba = valeur.match(/^rgba?\(([^)]+)\)$/);
  if (!rgba) throw new Error(`Couleur illisible : ${valeur}`);
  const p = rgba[1]!.split(",").map((x) => parseFloat(x));
  return [p[0]!, p[1]!, p[2]!, p[3] ?? 1];
}

const luminance = ([r, g, b]: Rgba) => {
  const c = [r, g, b].map((x) => x / 255).map((x) => (x <= 0.03928 ? x / 12.92 : ((x + 0.055) / 1.055) ** 2.4));
  return 0.2126 * c[0]! + 0.7152 * c[1]! + 0.0722 * c[2]!;
};
const contraste = (a: Rgba, b: Rgba) => {
  const [la, lb] = [luminance(a), luminance(b)];
  return (Math.max(la, lb) + 0.05) / (Math.min(la, lb) + 0.05);
};
/** Verre posé sur le fond : composition alpha. */
const poser = (verre: Rgba, fond: Rgba): Rgba => [0, 1, 2].map((i) => verre[i]! * verre[3] + fond[i]! * (1 - verre[3])).concat(1) as Rgba;

function bloc(source: string, selecteur: string): string {
  const debut = source.indexOf(selecteur);
  if (debut < 0) throw new Error(`Bloc ${selecteur} introuvable`);
  return source.slice(source.indexOf("{", debut) + 1, source.indexOf("}", debut));
}

describe("Verre : lisibilité sur le pire fond (WCAG AA)", () => {
  const themes = [
    ["clair", bloc(jetons, ":root {")],
    ["sombre", bloc(jetons, ':root[data-theme="dark"]')],
  ] as const;

  for (const [nom, tokens] of themes) {
    for (const surface of ["--verre", "--verre-fort"]) {
      it(`thème ${nom} : texte, texte secondaire et accent restent à 4,5:1 sur ${surface}`, () => {
        const fond = poser(couleur(jeton(tokens, surface)), couleur(jeton(tokens, "--fond-pire")));
        for (const texte of ["--text", "--text-2", "--accent"]) {
          expect(contraste(couleur(jeton(tokens, texte)), fond), `${texte} sur ${surface}`).toBeGreaterThanOrEqual(4.5);
        }
      });
    }

    it(`thème ${nom} : le contour des champs atteint 3:1 sur le verre fort`, () => {
      const fond = poser(couleur(jeton(tokens, "--verre-fort")), couleur(jeton(tokens, "--fond-pire")));
      expect(contraste(couleur(jeton(tokens, "--line-strong")), fond)).toBeGreaterThanOrEqual(3);
    });
  }

  it("le thème sombre suivant Windows définit les mêmes jetons de verre que le thème sombre choisi", () => {
    const media = bloc(jetons, ':root:not([data-theme="light"])');
    const choisi = bloc(jetons, ':root[data-theme="dark"]');
    const verre = (b: string) => [...b.matchAll(/(--(?:verre|flou|wallpaper|fond-pire|separateur|piste|voile)[a-z-]*):\s*([^;]+);/g)].map((m) => `${m[1]}=${m[2]}`).sort();
    expect(verre(media)).toEqual(verre(choisi));
    expect(verre(media).length).toBeGreaterThan(10);
  });
});

describe("Verre : replis", () => {
  it("rend les surfaces opaques si l'utilisateur demande moins de transparence", () => {
    expect(jetons).toContain("@media (prefers-reduced-transparency: reduce)");
    expect(bloc(jetons, "@media (prefers-reduced-transparency: reduce)")).toContain("--flou: none");
  });

  it("rend les surfaces opaques si le moteur ne sait pas flouer", () => {
    expect(jetons).toContain("@supports not ((backdrop-filter: blur(1px))");
  });

  it("ne floute jamais en dur : tout flou passe par un jeton remplaçable (aucun en style plat)", () => {
    const flous = [...css.matchAll(/(?<!-webkit-)backdrop-filter:\s*([^;}]+)/g)].map((m) => m[1]!.trim());
    // Style plat : plus aucun flou dans les composants. S'il revient, il doit passer par un jeton --flou*.
    flous.filter((v) => !v.startsWith("var(--flou")).forEach((v) => expect(v).toBe("none"));
  });

  it("garde un style lisible en thème Windows à contraste élevé", () => {
    expect(css).toContain("@media (forced-colors: active)");
  });
});
