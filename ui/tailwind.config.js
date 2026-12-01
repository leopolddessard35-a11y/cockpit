/**
 * Tailwind branché sur les jetons de src/styles/tokens.css (seule source des valeurs visuelles).
 * La palette par défaut de Tailwind est volontairement remplacée : impossible d'utiliser un vert,
 * un orange ou un rouge hors des jetons de santé (CDC §10).
 * @type {import('tailwindcss').Config}
 */
export default {
  content: ["./index.html", "./src/**/*.{ts,tsx}"],
  theme: {
    colors: {
      transparent: "transparent",
      current: "currentColor",
      bg: "var(--bg)",
      surface: "var(--surface)",
      "surface-2": "var(--surface-2)",
      side: "var(--side)",
      text: "var(--text)",
      "text-2": "var(--text-2)",
      line: "var(--line)",
      "line-strong": "var(--line-strong)",
      accent: "var(--accent)",
      "accent-fill": "var(--accent-fill)",
      "accent-ink": "var(--accent-ink)",
      "accent-soft": "var(--accent-soft)",
      // Réservés à la santé des projets.
      ok: "var(--ok)",
      "ok-soft": "var(--ok-soft)",
      warn: "var(--warn)",
      "warn-soft": "var(--warn-soft)",
      bad: "var(--bad)",
      "bad-soft": "var(--bad-soft)",
    },
    fontFamily: {
      sans: "var(--font)",
      mono: "var(--font-mono)",
    },
    // Quatre tailles seulement (CDC §10).
    fontSize: {
      titre: ["var(--fs-title)", { lineHeight: "1.25" }],
      "sous-titre": ["var(--fs-subtitle)", { lineHeight: "1.35" }],
      corps: ["var(--fs-body)", { lineHeight: "1.45" }],
      note: ["var(--fs-note)", { lineHeight: "1.4" }],
    },
    fontWeight: {
      normal: "var(--fw-regular)",
      semibold: "var(--fw-strong)",
    },
    borderRadius: {
      none: "0",
      r1: "var(--r1)",
      r2: "var(--r2)",
      full: "9999px",
    },
    extend: {
      boxShadow: { doux: "var(--shadow)" },
      transitionDuration: { rapide: "150ms", moyen: "200ms" },
    },
  },
  // L'utilitaire « ring » de Tailwind entre en conflit avec la classe .ring (anneau de santé) des maquettes.
  corePlugins: { ringWidth: false },
  plugins: [],
};
