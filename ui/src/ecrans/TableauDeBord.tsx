import { useState } from "react";
import type { Instantane } from "../pont/contrat";
import { jourMois, joursEntre, signe } from "../format";
import { JaugeBudget } from "../composants/Jauge";
import { BadgeSante, PointSante } from "../composants/Sante";
import { LIBELLE_SANTE } from "../format";

const JOURS_FRISE = 42;

/**
 * Tableau de bord (CDC §4) : bandeau, grille des 8 projets triés par urgence,
 * frise des 6 prochaines semaines, panneau budgets avec tri par écart et export CSV.
 */
export function TableauDeBord(props: {
  donnees: Instantane;
  ouvrirPanneau: (id: string) => void;
  allerAujourdhui: () => void;
  allerRelances: () => void;
  exporterCsv: (csv: string) => void;
  creerProjet: () => void;
}) {
  const d = props.donnees;
  const [tri, setTri] = useState<"ecart" | "nom">("ecart");
  const position = (iso: string) => (joursEntre(d.debutFrise, iso) / JOURS_FRISE) * 100;
  const semaines = [0, 1, 2, 3, 4, 5].map((i) => {
    const date = new Date(`${d.debutFrise}T12:00:00Z`);
    date.setUTCDate(date.getUTCDate() + i * 7);
    return { gauche: (i / 6) * 100, libelle: jourMois(date.toISOString().slice(0, 10)) };
  });
  const finFrise = (() => {
    const date = new Date(`${d.debutFrise}T12:00:00Z`);
    date.setUTCDate(date.getUTCDate() + JOURS_FRISE - 1);
    return date.toISOString().slice(0, 10);
  })();
  const feries = d.feries.filter((f) => position(f.date) >= 0 && position(f.date) <= 100);
  // Seuls les projets en run ont une enveloppe à suivre ; un projet en build est estimé et vendu tel quel.
  const budgets = d.projets
    .filter((p) => p.suiviEnveloppe)
    .slice()
    .sort((a, b) => (tri === "ecart" ? b.budget.ecartPourcent - a.budget.ecartPourcent : a.nom.localeCompare(b.nom, "fr")));
  const majBudgets = budgets.map((p) => p.budget.majLe).filter((x): x is string => !!x).sort().at(-1);

  const exporter = () => {
    const lignes = [["Projet", "Prévu (j)", "Consommé (j)", "%", "Reste à faire (j)", "Projection (j)", "Écart (j)", "Écart (%)"]];
    budgets.forEach((p) => {
      const b = p.budget;
      lignes.push([p.nom, b.prevu, b.consomme, b.pourcentage, b.resteAFaire, b.projection, b.ecart, b.ecartPourcent].map(String));
    });
    props.exporterCsv(lignes.map((l) => l.map((c) => `"${c.replace(/"/g, '""')}"`).join(";")).join("\r\n"));
  };

  return (
    <>
      <div className="strip">
        <button className="stat" onClick={props.allerAujourdhui}><b className="mono">{d.actions.filter((a) => !a.faite).length}</b><span className="t4">actions du jour</span></button>
        <button className="stat" onClick={props.allerAujourdhui}><b className="mono">{d.echeances.length}</b><span className="t4">échéances sous 7 jours</span></button>
        <button className="stat" onClick={props.allerRelances}><b className="mono">{d.relances.length}</b><span className="t4">relances à faire</span></button>
      </div>

      <section className="sec" aria-labelledby="h-proj">
        <div className="sec-head">
          <h2 className="t2" id="h-proj">{d.projets.length} projets, du plus urgent au plus serein</h2>
          <div style={{ display: "flex", gap: 16, alignItems: "center", flexWrap: "wrap" }}>
            <span className="t4">Survolez la santé pour voir son explication</span>
            <button className="btn" onClick={props.creerProjet}>Créer un projet</button>
          </div>
        </div>
        <div className="grid4">
          {d.projets.map((p) => (
            <div key={p.id} className="card card-btn" style={{ position: "relative" }}>
              <button
                className="link"
                style={{ color: "var(--text)", display: "flex", flexDirection: "column", gap: 4, width: "100%" }}
                onClick={() => props.ouvrirPanneau(p.id)}
                aria-label={`${p.nom}, ${p.client}, santé ${LIBELLE_SANTE[p.sante.niveau].toLowerCase()}, ${p.suiviEnveloppe ? `, enveloppe à ${p.budget.pourcentage} %` : ""}. Ouvrir l'aperçu`}
              >
                <span className="t2" style={{ minWidth: 0 }}>{p.nom}</span>
                <span className="t4">{p.client}</span>
              </button>
              <span style={{ alignSelf: "flex-start", display: "flex", gap: 8, flexWrap: "wrap" }}>
                <BadgeSante sante={p.sante} />
                {p.mode && <span className="tag">{p.mode === "run" ? "Run" : "Build"}</span>}
                {p.modules.length > 0 && <span className="tag">{p.modules.join(" · ")}</span>}
              </span>
              {p.prochaineEcheance && (
                <div style={{ width: "100%" }}>
                  <div className="meta"><span className="t4">Prochaine échéance</span><span className="strong mono">{jourMois(p.prochaineEcheance.date)}</span></div>
                  <p className="t4">{p.prochaineEcheance.libelle}</p>
                </div>
              )}
              {p.suiviEnveloppe && (
                <div style={{ width: "100%", display: "flex", flexDirection: "column", gap: 8 }}>
                  <div className="meta"><span className="t4">Enveloppe</span><span className="strong mono">{p.budget.pourcentage} %</span></div>
                  <JaugeBudget pourcentage={p.budget.pourcentage} />
                </div>
              )}
            </div>
          ))}
        </div>
      </section>

      <section className="sec" aria-labelledby="h-fr">
        <div className="sec-head">
          <h2 className="t2" id="h-fr">Échéances des 6 prochaines semaines</h2>
          <span className="t4">du {jourMois(d.debutFrise)} au {jourMois(finFrise)}</span>
        </div>
        <div className="card frise">
          <div className="fr-inner">
            <div className="fr-head">
              <span />
              <div className="fr-weeks">{semaines.map((s) => <span key={s.libelle} style={{ left: `${s.gauche}%` }}>{s.libelle}</span>)}</div>
            </div>
            {d.projets.map((p) => (
              <div className="fr-lane" key={p.id}>
                <span className="fr-name"><PointSante sante={p.sante} />{p.nom}</span>
                <div className="fr-track">
                  {semaines.map((s) => <span key={s.libelle} className="fr-grid" style={{ left: `${s.gauche}%` }} />)}
                  {feries.map((f) => <span key={f.date} className="fr-ferie" style={{ left: `${position(f.date)}%` }} title={`${jourMois(f.date)} : jour férié (${f.libelle})`} />)}
                  <span className="fr-today" style={{ left: `${position(d.aujourdhui)}%` }} title={`Aujourd'hui, ${jourMois(d.aujourdhui)}`} />
                  {d.jalons
                    .filter((j) => j.projetId === p.id && position(j.date) >= 0 && position(j.date) <= 100)
                    .map((j) => {
                      const tip = `${jourMois(j.date)} · ${j.libelle}`;
                      return (
                        <button
                          key={j.date + j.libelle}
                          className={`mk${j.type === "livraison" ? " liv" : ""}`}
                          style={{ left: `calc(${position(j.date)}% - 8px)` }}
                          data-tip={tip}
                          aria-label={`${j.type === "livraison" ? "MEP" : "Jalon"} : ${tip}`}
                          onClick={() => props.ouvrirPanneau(p.id)}
                        />
                      );
                    })}
                </div>
              </div>
            ))}
          </div>
        </div>
        <div className="leg t4">
          <span><i className="lg-c" />Jalon</span>
          <span><i className="lg-d" />MEP</span>
          <span><i style={{ width: 2, height: 12, background: "var(--accent)" }} />Aujourd'hui</span>
          <span><i style={{ width: 8, height: 12, background: "var(--surface-2)", border: "1px solid var(--line)" }} />Jour férié</span>
        </div>
      </section>

      {budgets.length > 0 && <section className="sec" aria-labelledby="h-bud">
        <div className="sec-head">
          <h2 className="t2" id="h-bud">Enveloppes d'évolutions, en jours</h2>
          <div style={{ display: "flex", gap: 8, alignItems: "center", flexWrap: "wrap" }}>
            {majBudgets && <span className="t4">Mis à jour le {jourMois(majBudgets)} · seuils : 85 % et 100 %</span>}
            <button className="btn" onClick={() => setTri(tri === "ecart" ? "nom" : "ecart")}>{tri === "ecart" ? "Trier par nom" : "Trier par écart"}</button>
            <button className="btn" onClick={exporter}>Exporter en CSV</button>
          </div>
        </div>
        <div className="card tbl-wrap" style={{ padding: 0 }}>
          <table>
            <caption className="t4" style={{ position: "absolute", left: -9999 }}>Enveloppes triées {tri === "ecart" ? "par écart" : "par nom"}</caption>
            <thead>
              <tr>
                <th scope="col">Projet</th><th scope="col">Prévu</th><th scope="col">Consommé</th><th scope="col">%</th>
                <th scope="col">Reste à faire</th><th scope="col">Projection</th><th scope="col">Écart</th>
              </tr>
            </thead>
            <tbody>
              {budgets.map((p) => {
                const b = p.budget;
                return (
                  <tr key={p.id} className={b.ecart > 0 ? "over" : ""}>
                    <td><button className="link" style={{ color: "var(--text)" }} onClick={() => props.ouvrirPanneau(p.id)}>{p.nom}</button></td>
                    <td className="mono">{b.prevu}</td><td className="mono">{b.consomme}</td><td className="mono">{b.pourcentage} %</td>
                    <td className="mono">{b.resteAFaire}</td><td className="mono">{b.projection}</td>
                    <td className="mono">{signe(b.ecart)} j ({signe(b.ecartPourcent)} %)</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      </section>}
    </>
  );
}
