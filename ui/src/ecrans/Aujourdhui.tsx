import type { Instantane } from "../pont/contrat";
import { CLASSE_SANTE, LIBELLE_SANTE, jourMois } from "../format";
import { PointSante } from "../composants/Sante";
import { SectionLivraisons, type ActionsLivraison } from "../composants/Livraisons";
import { SectionRelances, type ActionsRelance } from "./SectionRelances";

const CIRCONFERENCE = 2 * Math.PI * 46;

/**
 * Vue « Aujourd'hui » (CDC §2, §5) : actions du jour, échéances proches, relances.
 * L'anneau de santé, l'histogramme de charge et les tuiles de projet viennent des maquettes (décision n° 3).
 */
export function Aujourdhui(props: {
  donnees: Instantane;
  filtreProjet: string | null;
  filtrer: (id: string | null) => void;
  ouvrirPanneau: (id: string) => void;
  ouvrirFiche: (id: string) => void;
  allerTableau: () => void;
  marquerAction: (id: string, faite: boolean) => void;
  relances: ActionsRelance;
  livraisons: ActionsLivraison;
}) {
  const { donnees: d, filtreProjet: pf } = props;
  const nomProjet = (id: string) => d.projets.find((p) => p.id === id)?.nom ?? "";
  const actions = d.actions.filter((a) => !pf || a.projetId === pf);
  const aFaire = d.actions.filter((a) => !a.faite).length;
  const echeances = d.echeances.filter((e) => !pf || e.projetId === pf);

  // Anneau : part de chaque niveau de santé.
  let cumul = 0;
  const segments = (["rouge", "orange", "vert"] as const).map((niveau) => {
    const n = d.projets.filter((p) => p.sante.niveau === niveau).length;
    const longueur = Math.max((n / d.projets.length) * CIRCONFERENCE - 4, 0);
    const segment = { niveau, n, dash: `${longueur.toFixed(1)} ${CIRCONFERENCE.toFixed(1)}`, decalage: (-cumul).toFixed(1) };
    cumul += (n / d.projets.length) * CIRCONFERENCE;
    return segment;
  });

  // Histogramme : actions, échéances et relances par jour ouvré à venir.
  const barres = d.joursOuvresAVenir.map((jour) => {
    const n =
      d.actions.filter((a) => a.echeance === jour && (!pf || a.projetId === pf)).length +
      d.echeances.filter((e) => e.date === jour && (!pf || e.projetId === pf)).length +
      d.relances.filter((r) => r.butoir === jour && (!pf || r.projetId === pf)).length;
    return { jour, n };
  });

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: 32 }}>
      <section className="viz" aria-label="Vue d'ensemble graphique">
        <div className="card viz-card">
          <p className="t4">Santé des {d.projets.length} projets</p>
          <div className="donut">
            <svg className="ring" viewBox="0 0 128 128" aria-hidden="true">
              <circle className="ring-bg" cx="64" cy="64" r="46" />
              {segments.map((s) => (
                <circle key={s.niveau} className={`ring-seg ${CLASSE_SANTE[s.niveau]}`} cx="64" cy="64" r="46" style={{ strokeDasharray: s.dash, strokeDashoffset: s.decalage }} />
              ))}
            </svg>
            <div className="donut-c">
              <b>{d.projets.length}</b>
              <span className="t4">projets</span>
            </div>
          </div>
          <ul className="legend">
            {segments.map((s) => (
              <li key={s.niveau}>
                <span className={`dot ${CLASSE_SANTE[s.niveau]}`} aria-hidden="true" />
                {s.n} {LIBELLE_SANTE[s.niveau].toLowerCase()}{s.niveau === "vert" && s.n > 1 ? "s" : ""}
              </li>
            ))}
          </ul>
        </div>
        <div className="card viz-card">
          <p className="t4">Charge des {barres.length} prochains jours ouvrés : actions, échéances et relances</p>
          <div className="bars" role="img" aria-label={`Charge par jour : ${barres.map((b) => `${jourMois(b.jour)}, ${b.n}`).join(" ; ")}`}>
            {barres.map((b) => (
              <div className="bar-col" key={b.jour}>
                <span className="t4 mono">{b.n}</span>
                <i className={b.jour === d.aujourdhui ? "today" : ""} style={{ height: Math.max(4, b.n * 20) }} />
                <span className="t4 mono">{jourMois(b.jour)}</span>
              </div>
            ))}
          </div>
        </div>
      </section>

      <SectionLivraisons livraisons={d.livraisons.filter((l) => !pf || l.projetId === pf)} actions={props.livraisons} ouvrirFiche={props.ouvrirFiche} />

      <section className="sec" aria-label="Navigation par projet">
        <div className="sec-head">
          <h2 className="t2">Naviguer par projet</h2>
          <span className="t4">L'anneau indique l'enveloppe consommée (projets en run)</span>
        </div>
        <div className="pnav" role="group" aria-label="Filtrer par projet">
          <button className={`tile tile-all${pf ? "" : " on"}`} aria-pressed={!pf} onClick={() => props.filtrer(null)}>Tous les projets</button>
          {d.projets.map((p) => (
            <button
              key={p.id}
              className={`tile${pf === p.id ? " on" : ""}`}
              aria-pressed={pf === p.id}
              aria-label={`${p.nom}, santé ${LIBELLE_SANTE[p.sante.niveau].toLowerCase()}${p.suiviEnveloppe ? `, enveloppe à ${p.budget.pourcentage} %` : ""}`}
              onClick={() => props.filtrer(pf === p.id ? null : p.id)}
            >
              <svg className="mini" viewBox="0 0 36 36" aria-hidden="true">
                <circle className="m-bg" cx="18" cy="18" r="14" />
                {p.suiviEnveloppe && <circle className="m-fg" cx="18" cy="18" r="14" style={{ strokeDasharray: `${((Math.min(p.budget.pourcentage, 100) / 100) * 87.96).toFixed(1)} 88` }} />}
              </svg>
              <span className="tile-t">
                <span className="tile-n">{p.nom}</span>
                <span className="t4" style={{ display: "flex", gap: 8, alignItems: "center" }}>
                  <PointSante sante={p.sante} />
                  {LIBELLE_SANTE[p.sante.niveau]}{p.suiviEnveloppe ? ` · enveloppe ${p.budget.pourcentage} %` : ""}
                </span>
              </span>
            </button>
          ))}
        </div>
        {pf && (
          <div className="banner">
            <span>Vue filtrée sur <b>{nomProjet(pf)}</b></span>
            <div style={{ display: "flex", gap: 8 }}>
              <button className="btn btn-primary" onClick={() => props.ouvrirFiche(pf)}>Ouvrir la fiche</button>
              <button className="btn btn-quiet" onClick={() => props.filtrer(null)}>Tout afficher</button>
            </div>
          </div>
        )}
      </section>

      <div className="cols">
        <div style={{ display: "flex", flexDirection: "column", gap: 32, minWidth: 0 }}>
          <section className="sec" aria-labelledby="h-act">
            <div className="sec-head">
              <h2 className="t2" id="h-act">Actions du jour</h2>
              <span className="t4">{aFaire} à faire</span>
            </div>
            <div className="card" style={{ padding: "4px 16px" }}>
              {actions.length === 0 ? (
                <p className="t4" style={{ padding: "12px 0" }}>Aucune action pour ce projet.</p>
              ) : (
                <ul className="list">
                  {actions.map((a) => (
                    <li className="row" key={a.id}>
                      <label className="chk">
                        <input type="checkbox" id={`action-${a.id}`} checked={a.faite} onChange={() => props.marquerAction(a.id, !a.faite)} />
                        <span className={a.faite ? "done-t" : ""}>{a.titre}</span>
                      </label>
                      <span className="tag">{a.type}</span>
                      <span className="t4 mono">{a.echeance ? jourMois(a.echeance) : "sans date"}</span>
                    </li>
                  ))}
                </ul>
              )}
            </div>
          </section>
          <section className="sec" aria-labelledby="h-ech">
            <div className="sec-head">
              <h2 className="t2" id="h-ech">Échéances sous 7 jours</h2>
              <button className="link t4" onClick={props.allerTableau}>Voir la frise</button>
            </div>
            <div className="card" style={{ padding: "4px 16px" }}>
              {echeances.length === 0 ? (
                <p className="t4" style={{ padding: "12px 0" }}>Aucune échéance sous 7 jours pour ce projet.</p>
              ) : (
                <ul className="list">
                  {echeances.map((e) => (
                    <li className="row" key={e.date + e.libelle} style={{ gridTemplateColumns: "48px minmax(0,1fr) auto" }}>
                      <span className="strong mono">{jourMois(e.date)}</span>
                      <span>
                        {e.libelle}
                        <br />
                        <button className="link t4" onClick={() => props.ouvrirPanneau(e.projetId)}>{nomProjet(e.projetId)}</button>
                      </span>
                      <span className="t4">{e.precision}</span>
                    </li>
                  ))}
                </ul>
              )}
            </div>
          </section>
        </div>
        <SectionRelances donnees={d} filtreProjet={pf} detail={false} actions={props.relances} />
      </div>
    </div>
  );
}
