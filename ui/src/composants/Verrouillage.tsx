import { useEffect, useRef, useState } from "react";

/** Délai d'inactivité avant le verrouillage de l'écran (CDC §11). */
export const DELAI_VERROUILLAGE_MS = 15 * 60 * 1000;

/**
 * Verrouillage après inactivité : l'écran se couvre, pour qu'un passant ne lise pas vos échanges. Il ne remplace pas la session Windows
 * (les données restent chiffrées sur le disque, la clé est liée à votre compte Windows). Rien ne se perd : on reprend là où l'on était.
 */
export function Verrouillage({ delaiMs = DELAI_VERROUILLAGE_MS }: { delaiMs?: number }) {
  const [verrouille, setVerrouille] = useState(false);
  const minuteur = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  const bouton = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    const armer = () => {
      clearTimeout(minuteur.current);
      minuteur.current = setTimeout(() => setVerrouille(true), delaiMs);
    };
    const activite = () => { if (!verrouille) armer(); };
    const evenements = ["mousemove", "mousedown", "keydown", "wheel", "touchstart"] as const;
    evenements.forEach((e) => window.addEventListener(e, activite, { passive: true }));
    armer();
    return () => {
      clearTimeout(minuteur.current);
      evenements.forEach((e) => window.removeEventListener(e, activite));
    };
  }, [delaiMs, verrouille]);

  useEffect(() => { if (verrouille) bouton.current?.focus(); }, [verrouille]);

  if (!verrouille) return null;
  return (
    <div className="verrou" role="dialog" aria-modal="true" aria-label="Cockpit verrouillé">
      <div className="verrou-carte">
        <h2 className="t2">Cockpit est verrouillé</h2>
        <p className="t4">Écran couvert après {Math.round(delaiMs / 60000)} minutes sans activité. Vos données sont intactes et chiffrées sur le disque.</p>
        <button ref={bouton} className="btn btn-primary" onClick={() => setVerrouille(false)}>Déverrouiller</button>
      </div>
    </div>
  );
}
