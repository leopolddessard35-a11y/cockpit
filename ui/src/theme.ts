import { useEffect, useState } from "react";

/**
 * Thème : suit le réglage de Windows par défaut (CDC §10) ; le bouton des maquettes force
 * le thème opposé à celui affiché (décision n° 3). Le choix est mémorisé sur ce poste.
 */
export type ChoixTheme = "systeme" | "clair" | "sombre";

const CLE = "cockpit.theme";

function lire(): ChoixTheme {
  try {
    const v = localStorage.getItem(CLE);
    return v === "clair" || v === "sombre" ? v : "systeme";
  } catch {
    return "systeme";
  }
}

const systemeSombre = () => typeof matchMedia === "function" && matchMedia("(prefers-color-scheme: dark)").matches;

export function useTheme() {
  const [choix, setChoix] = useState<ChoixTheme>(lire);
  const [sombreSysteme, setSombreSysteme] = useState(systemeSombre);

  useEffect(() => {
    if (typeof matchMedia !== "function") return;
    const requete = matchMedia("(prefers-color-scheme: dark)");
    const changer = () => setSombreSysteme(requete.matches);
    requete.addEventListener?.("change", changer);
    return () => requete.removeEventListener?.("change", changer);
  }, []);

  useEffect(() => {
    const racine = document.documentElement;
    if (choix === "systeme") racine.removeAttribute("data-theme");
    else racine.setAttribute("data-theme", choix === "sombre" ? "dark" : "light");
    try {
      if (choix === "systeme") localStorage.removeItem(CLE);
      else localStorage.setItem(CLE, choix);
    } catch {
      /* stockage indisponible : le choix vaut pour la session */
    }
  }, [choix]);

  const sombre = choix === "sombre" || (choix === "systeme" && sombreSysteme);
  return {
    sombre,
    basculer: () => setChoix(sombre ? "clair" : "sombre"),
    libelle: sombre ? "Passer en mode clair" : "Passer en mode sombre",
  };
}
