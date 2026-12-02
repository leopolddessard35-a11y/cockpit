import { useEffect, useRef } from "react";
import type { ProjetResume } from "../pont/contrat";
import { jourMois, signe } from "../format";
import { Icone } from "./Icones";
import { JaugeBudget } from "./Jauge";
import { BadgeSante } from "./Sante";

/** Aperçu d'un projet dans un panneau latéral, jamais dans une fenêtre bloquante (CDC §10). */
export function PanneauProjet({ projet, fermer, ouvrirFiche }: { projet: ProjetResume; fermer: () => void; ouvrirFiche: () => void }) {
  const bouton = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    const precedent = document.activeElement as HTMLElement | null;
    bouton.current?.focus();
    return () => precedent?.focus?.();
  }, [projet.id]);

  const b = projet.budget;
  return (
    <aside className="panel" aria-label={`Aperçu du projet ${projet.nom}`}>
      <div className="rel-head">
        <div>
          <h2 className="t2">{projet.nom}</h2>
          <p className="t4">{projet.client}</p>
        </div>
        <button ref={bouton} className="btn btn-icon btn-quiet tip tip-r" onClick={fermer} aria-label="Fermer le panneau" data-tip="Fermer (Échap)">
          <Icone nom="close" />
        </button>
      </div>
      <div style={{ display: "flex", flexDirection: "column", gap: 8, alignItems: "flex-start" }}>
        <BadgeSante sante={projet.sante} />
        <p>{projet.sante.raison}</p>
      </div>
      {projet.suiviEnveloppe && <div style={{ display: "flex", flexDirection: "column", gap: 8 }}>
        <div className="meta">
          <span className="t4">Enveloppe</span>
          <span className="strong mono">{b.consomme} j / {b.prevu} j</span>
        </div>
        <JaugeBudget pourcentage={b.pourcentage} />
        <p className="t4">Projection {b.projection} j · écart {signe(b.ecart)} j ({signe(b.ecartPourcent)} %) · {b.majLe ? `mis à jour le ${jourMois(b.majLe)}` : "aucun lot saisi"}</p>
      </div>}
      {projet.prochaineEcheance && (
        <div>
          <p className="t4">Prochaine échéance</p>
          <p className="strong">{jourMois(projet.prochaineEcheance.date)} · {projet.prochaineEcheance.libelle}</p>
        </div>
      )}
      <div>
        <p className="t4">Attente client</p>
        <p>{projet.attente}</p>
      </div>
      <div>
        <p className="t4">Derniers échanges</p>
        <ul className="list">
          {projet.echanges.slice(0, 2).map((e) => (
            <li key={e.date + e.objet} style={{ padding: "8px 0", borderTop: "1px solid var(--line)" }}>
              <span className="strong">{e.objet}</span>
              <br />
              <span className="t4">{e.sens} · {e.contact} · {jourMois(e.date)}</span>
            </li>
          ))}
        </ul>
      </div>
      <div style={{ display: "flex", gap: 8, marginTop: "auto" }}>
        <button className="btn btn-primary" onClick={ouvrirFiche}>Ouvrir la fiche</button>
      </div>
    </aside>
  );
}
