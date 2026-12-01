import type { Sante } from "../pont/contrat";
import { CLASSE_SANTE, LIBELLE_SANTE } from "../format";

/**
 * Indicateur de santé : seule utilisation du vert, de l'orange et du rouge (CDC §10).
 * L'info-bulle explique la couleur, au survol et au focus clavier (CDC §4).
 */
export function BadgeSante({ sante, aDroite = false, focusable = true }: { sante: Sante; aDroite?: boolean; focusable?: boolean }) {
  return (
    <span
      className={`badge tip${aDroite ? " tip-r" : ""} ${CLASSE_SANTE[sante.niveau]}`}
      data-tip={sante.infoBulle}
      tabIndex={focusable ? 0 : undefined}
      aria-label={sante.infoBulle}
    >
      <span className="dot" aria-hidden="true" />
      {LIBELLE_SANTE[sante.niveau]}
    </span>
  );
}

export function PointSante({ sante }: { sante: Sante }) {
  return <span className={`dot ${CLASSE_SANTE[sante.niveau]}`} aria-hidden="true" />;
}
