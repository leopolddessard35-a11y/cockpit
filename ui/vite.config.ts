/// <reference types="vitest" />
import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

// Interface servie localement par WebView2 (dossier virtuel), sans aucun CDN : tout est embarqué.
export default defineConfig(({ mode }) => ({
  plugins: [react()],
  base: "./",
  build: {
    outDir: mode === "apercu" ? "dist-apercu" : "dist",
    // L'aperçu est publié en un seul fichier : pas de découpage en morceaux.
    assetsInlineLimit: mode === "apercu" ? 100_000_000 : 4096,
    cssCodeSplit: mode !== "apercu",
    rollupOptions: mode === "apercu" ? { output: { inlineDynamicImports: true } } : {},
  },
  test: {
    environment: "jsdom",
    globals: true,
    setupFiles: ["./src/test/preparation.ts"],
    css: false,
  },
}));
