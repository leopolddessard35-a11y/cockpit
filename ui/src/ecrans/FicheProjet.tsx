import { useCallback, useEffect, useState, type KeyboardEvent } from "react";
import { LIBELLE_STATUT_TEST } from "../recette";
import { ErreurSaisie, type StatutTest, type EntiteSupprimable, type FicheProjet as Fiche, type Pont, type Referentiel, type ResultatSaisie } from "../pont/contrat";
import { jourMois, libelleEtape, signe } from "../format";
import { Icone } from "../composants/Icones";
import { JaugeBudget } from "../composants/Jauge";
import { BadgeSante } from "../composants/Sante";
import { useNotifier } from "../composants/Notifications";
import { CartePreparation, LigneTest } from "../composants/Recette";
import { BoutonsLivraison, EtatPv, type ActionsLivraison } from "../composants/Livraisons";
import { FormulaireAvenant, FormulaireJalon, FormulaireLot, FormulaireProjet, FormulaireTache, FormulaireTest } from "../composants/Formulaires";

type Onglet = "ensemble" | "planning" | "todos" | "recette" | "budget" | "echanges" | "claude";
type Formulaire =
  | { type: "projet" }
  | { type: "jalon"; id: string | null }
  | { type: "lot"; id: string | null }
  | { type: "avenant"; id: string | null }
  | { type: "tache"; id: string | null }
  | { type: "test"; id: string | null };

const ONGLETS: [Onglet, string][] = [
  ["ensemble", "Vue d'ensemble"], ["planning", "Planning"], ["todos", "To-dos"], ["recette", "Recette"], ["budget", "Enveloppe"], ["echanges", "Échanges"], ["claude", "Claude"],
];
const jaugeDe = (ok: number, prevus: number) => (prevus === 0 ? "aucun test prévu" : `${ok} sur ${prevus} tests OK`);
const PRIORITES = { haute: "Haute", normale: "Normale", basse: "Basse" } as const;

/**
 * Fiche projet (maquette « Fiche projet ») : c'est ici que le chef de projet construit le planning
 * de ses projets (jalons, lots d'évolutions, tâches), en run comme en build.
 */
export function FicheProjet({ pont, projetId, aujourdhui, ongletInitial = "ensemble" }: { pont: Pont; projetId: string; aujourdhui: string; ongletInitial?: Onglet }) {
  const notifier = useNotifier();
  const [fiche, setFiche] = useState<Fiche | null>(null);
  const [referentiel, setReferentiel] = useState<Referentiel | null>(null);
  const [erreur, setErreur] = useState<string | null>(null);
  const [onglet, setOnglet] = useState<Onglet>(ongletInitial);
  const [formulaire, setFormulaire] = useState<Formulaire | null>(null);
  const [rapide, setRapide] = useState("");
  /** Module affiché : "" pour tout le projet (décision A32). */
  const [module, setModule] = useState("");

  const charger = useCallback(() => {
    pont.fiche(projetId).then((f) => {
      setFiche(f);
      setErreur(null);
    }).catch((e: unknown) => setErreur(e instanceof Error ? e.message : "La fiche n'a pas pu être chargée. Réessayer."));
    pont.referentiel().then(setReferentiel).catch(() => {});
  }, [pont, projetId]);

  useEffect(() => {
    charger();
    return pont.abonner(() => charger());
  }, [pont, charger]);

  const actionsLivraison: ActionsLivraison = {
    async avancer(jalonId, etape) {
      try {
        const r = await pont.executer({ type: "livraison.avancer", saisie: { jalonId, etape, date: null, numero: null } });
        notifier(r.message, etape === "retour" ? undefined : () => void pont.executer({ type: "livraison.avancer", saisie: { jalonId, etape: "retour", date: null, numero: null } }));
        charger();
      } catch (e) {
        notifier(e instanceof Error ? e.message : "L'étape n'a pas pu être enregistrée. Réessayer.");
      }
    },
    async copier(texte) {
      await navigator.clipboard?.writeText(texte).then(() => notifier("Message copié : le coller dans un mail à votre collègue.")).catch(() => notifier("La copie n'a pas abouti. Sélectionner le texte et le copier à la main."));
    },
  };
  const [filtreStatut, setFiltreStatut] = useState<"" | StatutTest>("");
  const livraisonsProjet = fiche ? fiche.jalons.filter((j) => j.livrable && !j.atteint) : [];
  const testsAffiches = fiche ? fiche.tests.filter((t) => !filtreStatut || t.statut === filtreStatut) : [];
  const changerStatutTest = async (testId: string, statut: StatutTest) => {
    try {
      const r = await pont.executer({ type: "test.statut", saisie: { testId, statut, resultatObtenu: null, versionTestee: null } });
      notifier(r.message);
      charger();
    } catch (e) {
      notifier(e instanceof Error ? e.message : "Le statut n'a pas pu être changé. Réessayer.");
    }
  };
  const termine = (r: ResultatSaisie) => {
    setFormulaire(null);
    notifier(r.message);
  };

  const supprimer = async (entite: EntiteSupprimable, id: string) => {
    try {
      const r = await pont.executer({ type: "supprimer", entite, id });
      setFormulaire(null);
      notifier(r.message, () => void pont.executer({ type: "restaurer", entite, id }));
    } catch (e) {
      notifier(e instanceof Error ? e.message : "La suppression n'a pas abouti. Réessayer.");
    }
  };

  const basculerTache = async (id: string) => {
    const t = fiche?.taches.find((x) => x.id === id);
    if (!t) return;
    await pont.executer({ type: "tache.enregistrer", saisie: { id, projetId, titre: t.titre, echeance: t.echeance, priorite: t.priorite, faite: !t.faite, confirmerJourNonOuvre: true, module: t.module } });
  };

  const creerRapidement = async () => {
    if (!rapide.trim()) return;
    try {
      const r = await pont.executer({ type: "tache.enregistrer", saisie: { id: null, projetId, titre: rapide, echeance: null, priorite: "normale", faite: false, confirmerJourNonOuvre: true, module: module || null } });
      setRapide("");
      notifier(r.message);
    } catch (e) {
      notifier(e instanceof ErreurSaisie ? e.message : "La tâche n'a pas pu être créée. Réessayer.");
    }
  };

  // Un projet en build est estimé et vendu tel quel : ni enveloppe, ni devis, ni avenant à suivre.
  const onglets = ONGLETS.filter(([o]) => o !== "budget" || fiche?.resume.suiviEnveloppe !== false);

  const toucheOnglets = (e: KeyboardEvent<HTMLDivElement>) => {
    if (e.key !== "ArrowRight" && e.key !== "ArrowLeft") return;
    const i = onglets.findIndex(([o]) => o === onglet);
    const suivant = onglets[(i + (e.key === "ArrowRight" ? 1 : onglets.length - 1)) % onglets.length]![0];
    setOnglet(suivant);
    e.currentTarget.querySelector<HTMLElement>(`#onglet-${suivant}`)?.focus();
  };

  if (erreur) {
    return (
      <div className="banner" role="alert">
        <div className="txt"><Icone nom="alert" /><p>{erreur}</p></div>
        <button className="btn btn-primary" onClick={charger}>Réessayer</button>
      </div>
    );
  }
  if (!fiche) return null;

  const r = fiche.resume;
  const b = r.budget;
  const clients = referentiel?.clients ?? [];
  const jalonEdite = formulaire?.type === "jalon" && formulaire.id ? fiche.jalons.find((j) => j.id === formulaire.id) ?? null : null;
  const lotEdite = formulaire?.type === "lot" && formulaire.id ? fiche.lots.find((l) => l.id === formulaire.id) ?? null : null;
  const avenantEdite = formulaire?.type === "avenant" && formulaire.id ? fiche.avenants.find((a) => a.id === formulaire.id) ?? null : null;
  const tacheEditee = formulaire?.type === "tache" && formulaire.id ? fiche.taches.find((t) => t.id === formulaire.id) ?? null : null;
  // Filtre par module : un élément sans module concerne tout le projet et reste visible.
  const visible = (m: string | null) => !module || m === null || m === module;
  const jalons = fiche.jalons.filter((j) => visible(j.module));
  const lots = fiche.lots.filter((l) => visible(l.module));
  const taches = fiche.taches.filter((t) => visible(t.module));
  const ouvertes = taches.filter((t) => !t.faite);
  const etiquetteModule = (m: string | null) => (m && !module && fiche.modules.length > 1 ? <span className="tag">{m}</span> : null);

  return (
    <>
      <section className="card hdr" aria-label="En-tête du projet">
        <div className="hdr-grid">
          <div style={{ display: "flex", flexDirection: "column", gap: 8, alignItems: "flex-start" }}>
            <span className="t4">Santé</span>
            <BadgeSante sante={r.sante} />
            <span className="t4">{r.sante.raison}</span>
          </div>
          {r.suiviEnveloppe && (
            <div style={{ display: "flex", flexDirection: "column", gap: 8 }}>
              <span className="t4">Enveloppe · {b.pourcentage} %</span>
              <JaugeBudget pourcentage={b.pourcentage} />
              <span className="t4">{b.consomme} j consommés sur {b.prevu} j</span>
            </div>
          )}
          <div style={{ display: "flex", flexDirection: "column", gap: 4 }}>
            <span className="t4">Prochaine échéance</span>
            {r.prochaineEcheance ? (
              <><span className="strong">{jourMois(r.prochaineEcheance.date)}</span><span className="t4">{r.prochaineEcheance.libelle}</span></>
            ) : (
              <button className="link" onClick={() => { setOnglet("planning"); setFormulaire({ type: "jalon", id: null }); }}>Poser un premier jalon</button>
            )}
          </div>
          <div style={{ display: "flex", flexDirection: "column", gap: 8, alignItems: "flex-start" }}>
            <span className="t4">
              {[fiche.mode === "run" ? "Run" : fiche.mode === "build" ? "Build" : null, fiche.modules.length ? fiche.modules.join(" · ") : null, fiche.statut === "actif" ? "actif" : fiche.statut === "termine" ? "terminé" : "archivé"].filter(Boolean).join(" · ")}
            </span>
            {fiche.lienClaude && (
              <a className="btn" href={fiche.lienClaude} target="_blank" rel="noopener noreferrer"><Icone nom="ext" />Ouvrir dans Claude</a>
            )}
            <button className="btn" onClick={() => setFormulaire({ type: "projet" })}>Modifier le projet</button>
          </div>
        </div>
      </section>

      {fiche.modules.length > 1 && (
        <div className="chips" role="group" aria-label="Filtrer par module">
          {["", ...fiche.modules].map((m) => (
            <button key={m || "tous"} className={`chip${module === m ? " is-on" : ""}`} aria-pressed={module === m} onClick={() => setModule(m)}>
              {m || "Tout le projet"}
            </button>
          ))}
        </div>
      )}

      <div className="tabs" role="tablist" aria-label="Sections de la fiche" onKeyDown={toucheOnglets}>
        {onglets.map(([id, libelle]) => (
          <button key={id} id={`onglet-${id}`} className={`tab${onglet === id ? " is-on" : ""}`} role="tab" aria-selected={onglet === id}
            aria-controls={`panneau-${id}`} tabIndex={onglet === id ? 0 : -1} onClick={() => setOnglet(id)}>
            {libelle}
          </button>
        ))}
      </div>

      <div id={`panneau-${onglet}`} role="tabpanel" aria-labelledby={`onglet-${onglet}`} style={{ display: "flex", flexDirection: "column", gap: 24 }}>
        {onglet === "ensemble" && (
          <div className="kv">
            <div className="card"><p className="t4">Depuis lundi dernier</p><p>{r.depuisLundi}</p></div>
            <div className="card"><p className="t4">Blocages et risques</p><p>{r.blocage}</p></div>
            <div className="card"><p className="t4">Attente client</p><p>{r.attente}</p></div>
            <div className="card"><p className="t4">À décider</p><p>{r.aDecider}</p></div>
            <div className="card"><p className="t4">Planning{module ? ` · ${module}` : ""}</p><p>{jalons.filter((j) => !j.atteint).length} jalon(s) à venir · {ouvertes.length} tâche(s) ouverte(s)</p></div>
            <div className="card"><p className="t4">Mots-clés d'import</p><p>{fiche.motsCles.length ? fiche.motsCles.join(", ") : "Aucun : les mails sont reconnus par le domaine du client."}</p></div>
          </div>
        )}

        {onglet === "planning" && (
          <section className="sec" aria-labelledby="h-planning">
            <div className="sec-head">
              <h2 className="t2" id="h-planning">Jalons et MEP</h2>
              <button className="btn btn-primary" onClick={() => setFormulaire({ type: "jalon", id: null })}>Ajouter un jalon</button>
            </div>
            {jalons.length === 0 ? (
              <div className="card empty">
                <p className="t2">Aucun jalon pour ce projet</p>
                <p className="t4">Posez les étapes clés : COPIL, recettes, PV, MEP. Elles apparaîtront sur la frise et dans la santé du projet.</p>
                <button className="btn btn-primary" onClick={() => setFormulaire({ type: "jalon", id: null })}>Ajouter un jalon</button>
              </div>
            ) : (
              <div className="card" style={{ padding: "4px 16px" }}>
                <ul className="list">
                  {jalons.map((j) => (
                    <li key={j.id} className="row" style={{ gridTemplateColumns: "56px minmax(0,1fr) auto auto" }}>
                      <span className="strong mono">{jourMois(j.date)}</span>
                      <span className={j.atteint ? "done-t" : ""}>{j.libelle} {etiquetteModule(j.module)}</span>
                      <span className="tag">{j.type === "livraison" ? "MEP" : "Jalon"}{j.atteint ? " · atteint" : ""}</span>
                      <button className="btn btn-quiet" onClick={() => setFormulaire({ type: "jalon", id: j.id })} aria-label={`Modifier ${j.libelle}`}>Modifier</button>
                      <EtatPv j={j} />
                      {(j.etatLivraison === "pv-a-emettre" || j.etatLivraison === "pv-attendu" || j.etatLivraison === "facturation" || j.etatLivraison === "terminee") && (
                        <span style={{ gridColumn: "2 / -1", display: "flex", gap: 8, flexWrap: "wrap" }}><BoutonsLivraison etat={j.etatLivraison} jalonId={j.id} actions={actionsLivraison} /></span>
                      )}
                    </li>
                  ))}
                </ul>
              </div>
            )}
          </section>
        )}

        {onglet === "todos" && (
          <section className="sec" aria-labelledby="h-todos">
            <div className="sec-head">
              <h2 className="t2" id="h-todos">To-dos</h2>
              <span className="t4">{ouvertes.length} à faire</span>
            </div>
            <div className="saisie-rapide">
              <label htmlFor="saisie-rapide" className="t4" style={{ position: "absolute", left: -9999 }}>Nouvelle tâche</label>
              <input id="saisie-rapide" className="inp" placeholder="Nouvelle tâche : un titre suffit, Entrée pour créer" value={rapide}
                onChange={(e) => setRapide(e.target.value)} onKeyDown={(e) => { if (e.key === "Enter") { e.preventDefault(); void creerRapidement(); } }} />
              <button className="btn" onClick={() => setFormulaire({ type: "tache", id: null })}>Détailler</button>
            </div>
            {taches.length > 0 && (
              <div className="card" style={{ padding: "4px 16px" }}>
                <ul className="list">
                  {taches.map((t) => (
                    <li key={t.id} className="row" style={{ gridTemplateColumns: "minmax(0,1fr) auto auto auto auto" }}>
                      <label className="chk">
                        <input type="checkbox" id={`tache-${t.id}`} checked={t.faite} onChange={() => void basculerTache(t.id)} />
                        <span className={t.faite ? "done-t" : ""}>{t.reference ? <span className="mono">{t.reference} · </span> : null}{t.titre}</span>
                      </label>
                      {etiquetteModule(t.module) ?? <span />}
                      <span className="tag">{PRIORITES[t.priorite]}</span>
                      <span className="t4 mono">{t.echeance ? jourMois(t.echeance) : "sans date"}</span>
                      <button className="btn btn-quiet" onClick={() => setFormulaire({ type: "tache", id: t.id })} aria-label={`Modifier ${t.titre}`}>Modifier</button>
                    </li>
                  ))}
                </ul>
              </div>
            )}
          </section>
        )}

        {onglet === "budget" && (
          <>
            <div className="strip">
              <div className="stat" style={{ cursor: "default" }}><span className="t4">Enveloppe</span><b className="mono">{b.prevu} j</b><span className="t4">lots signés · devis et avenants : {b.avenants}</span></div>
              <div className="stat" style={{ cursor: "default" }}><span className="t4">Consommé</span><b className="mono">{b.consomme} j</b><span className="t4">{b.pourcentage} % du prévu</span></div>
              <div className="stat" style={{ cursor: "default" }}><span className="t4">Reste à faire</span><b className="mono">{b.resteAFaire} j</b><span className="t4">estimé</span></div>
              <div className="stat" style={{ cursor: "default" }}><span className="t4">Projection de fin</span><b className="mono">{b.projection} j</b><span className="t4">écart {signe(b.ecart)} j ({signe(b.ecartPourcent)} %)</span></div>
            </div>
            <section className="sec" aria-labelledby="h-lots">
              <div className="sec-head">
                <h2 className="t2" id="h-lots">Lots d'évolutions</h2>
                <button className="btn btn-primary" onClick={() => setFormulaire({ type: "lot", id: null })}>Ajouter un lot</button>
              </div>
              {lots.length === 0 ? (
                <p className="t4">Aucun lot. Ajoutez le lot de souhaits du client dès qu'il arrive : il suivra les étapes jusqu'au devis signé.</p>
              ) : (
                <div className="card tbl-wrap" style={{ padding: 0 }}>
                  <table>
                    <thead><tr><th scope="col">Lot</th><th scope="col">Étape</th><th scope="col">Prévu</th><th scope="col">Consommé</th><th scope="col">Reste à faire</th><th scope="col">Mis à jour</th><th scope="col"><span style={{ position: "absolute", left: -9999 }}>Actions</span></th></tr></thead>
                    <tbody>
                      {lots.map((l) => (
                        <tr key={l.id} className={l.consomme + l.resteAFaire > l.prevu ? "over" : ""}>
                          <td>{l.libelle} {etiquetteModule(l.module)}</td><td><span className="tag">{libelleEtape(l.etape)}</span>{l.etiquette && <span className="t4"> · {l.ticketsOuverts} {l.ticketsOuverts > 1 ? "tickets ouverts" : "ticket ouvert"}</span>}</td><td className="mono">{l.prevu}</td><td className="mono">{l.consomme}</td><td className="mono">{l.resteAFaire}</td><td className="mono t4">{jourMois(l.majLe)}</td>
                          <td><button className="btn btn-quiet" onClick={() => setFormulaire({ type: "lot", id: l.id })} aria-label={`Modifier ${l.libelle}`}>Modifier</button></td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </section>
            <section className="sec" aria-labelledby="h-avenants">
              <div className="sec-head">
                <h2 className="t2" id="h-avenants">Devis et avenants</h2>
                <button className="btn" onClick={() => setFormulaire({ type: "avenant", id: null })}>Ajouter un devis ou un avenant</button>
              </div>
              {fiche.avenants.length === 0 ? <p className="t4">Aucun devis ni avenant.</p> : (
                <div className="card" style={{ padding: "4px 16px" }}>
                  <ul className="list">
                    {fiche.avenants.map((a) => (
                      <li key={a.id} className="row">
                        <span>{a.libelle}</span>
                        <span className="tag">{a.nature === "devis" ? "Devis" : "Avenant"} · {a.jours} j · {a.signe ? "signé" : "non signé"}</span>
                        <button className="btn btn-quiet" onClick={() => setFormulaire({ type: "avenant", id: a.id })} aria-label={`Modifier ${a.libelle}`}>Modifier</button>
                      </li>
                    ))}
                  </ul>
                </div>
              )}
            </section>
          </>
        )}

        {onglet === "recette" && (
          <section className="sec" aria-labelledby="h-recette">
            <div className="sec-head">
              <h2 className="t2" id="h-recette">Recette</h2>
              <button className="btn btn-primary" onClick={() => setFormulaire({ type: "test", id: null })}>Ajouter un test</button>
            </div>
            {livraisonsProjet.length > 0 && (
              <div style={{ display: "flex", flexDirection: "column", gap: 12 }}>
                {livraisonsProjet.map((j) => (
                  <CartePreparation key={j.id} pont={pont} apres={charger}
                    d={{ jalonId: j.id, libelle: j.libelle, date: j.date, jauge: jaugeDe(j.testsOk, j.testsPrevus), testsPrevus: j.testsPrevus, testsOk: j.testsOk, testsKo: j.testsKo, pretLe: j.pretLe, forcageMotif: j.forcageMotif, obstaclePret: j.obstaclePret }} />
                ))}
              </div>
            )}
            <div className="chips" role="group" aria-label="Filtrer les tests par statut" style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
              {(["", "a-preparer", "pret", "en-cours", "ok", "ko", "revalidation"] as const).map((s) => (
                <button key={s} className={`chip${filtreStatut === s ? " is-on" : ""}`} aria-pressed={filtreStatut === s} onClick={() => setFiltreStatut(s)}>
                  {s === "" ? `Tous (${fiche.tests.length})` : `${LIBELLE_STATUT_TEST[s]} (${fiche.tests.filter((t) => t.statut === s).length})`}
                </button>
              ))}
            </div>
            {testsAffiches.length === 0 ? (
              <div className="card empty">
                <p className="t2">{fiche.tests.length === 0 ? "Aucun test de recette" : "Aucun test avec ce statut"}</p>
                <p className="t4">Ajoutez les cas à jouer avant une livraison : elle ne pourra être déclarée prête que si ses tests sont OK.</p>
              </div>
            ) : (
              <div className="card" style={{ padding: "4px 16px" }}>
                <ul className="list">
                  {testsAffiches.map((t) => <LigneTest key={t.id} t={t} changer={changerStatutTest} modifier={(id) => setFormulaire({ type: "test", id })} />)}
                </ul>
              </div>
            )}
          </section>
        )}

        {onglet === "echanges" && (
          fiche.echanges.length === 0 ? (
            <div className="card empty"><p className="t2">Aucun échange classé</p><p className="t4">Les mails, captures et textes validés dans la boîte d'entrée apparaîtront ici.</p></div>
          ) : (
            <div className="card" style={{ padding: "4px 16px" }}>
              <ul className="list">
                {fiche.echanges.map((e) => (
                  <li key={e.date + e.objet} className="row" style={{ gridTemplateColumns: "72px minmax(0,1fr) auto" }}>
                    <span className="pill">{e.sens}</span>
                    <span><span className="strong">{e.objet}</span><br /><span className="t4">{e.contact}{e.nature ? ` · ${e.nature}` : ""}{e.tickets.length > 0 ? ` · ${e.tickets.join(", ")}` : ""}</span></span>
                    <span className="t4 mono">{e.date ? jourMois(e.date) : ""}</span>
                  </li>
                ))}
              </ul>
            </div>
          )
        )}

        {onglet === "claude" && (
          <div className="card empty">
            <p className="t2">Synthèses Claude : prévu en phase 2</p>
            <p className="t4">Le bloc COCKPIT collé en fin de session et l'archive d'export Claude alimenteront cet onglet.</p>
          </div>
        )}
      </div>

      {formulaire?.type === "projet" && referentiel && (
        <FormulaireProjet pont={pont} projet={fiche} clients={clients} methodes={referentiel.methodes} fermer={() => setFormulaire(null)} termine={termine}
          supprimer={() => void supprimer("projet", fiche.id)} />
      )}
      {formulaire?.type === "jalon" && (
        <FormulaireJalon pont={pont} projetId={projetId} jalon={jalonEdite} aujourdhui={aujourdhui} modules={fiche.modules} moduleParDefaut={module} devis={fiche.avenants.filter((a) => a.nature === "devis")} fermer={() => setFormulaire(null)} termine={termine}
          supprimer={jalonEdite ? () => void supprimer("jalon", jalonEdite.id) : undefined} />
      )}
      {formulaire?.type === "lot" && (
        <FormulaireLot pont={pont} projetId={projetId} lot={lotEdite} modules={fiche.modules} moduleParDefaut={module} fermer={() => setFormulaire(null)} termine={termine}
          supprimer={lotEdite ? () => void supprimer("lot", lotEdite.id) : undefined} />
      )}
      {formulaire?.type === "avenant" && (
        <FormulaireAvenant pont={pont} projetId={projetId} avenant={avenantEdite} fermer={() => setFormulaire(null)} termine={termine}
          supprimer={avenantEdite ? () => void supprimer("avenant", avenantEdite.id) : undefined} />
      )}
      {formulaire?.type === "test" && (
        <FormulaireTest pont={pont} projetId={projetId} test={fiche.tests.find((t) => t.id === formulaire.id) ?? null} livraisons={fiche.jalons.filter((j) => j.livrable)} fermer={() => setFormulaire(null)} termine={termine}
          supprimer={formulaire.id ? () => void supprimer("test", formulaire.id!) : undefined} />
      )}
      {formulaire?.type === "tache" && (
        <FormulaireTache pont={pont} projetId={projetId} tache={tacheEditee} modules={fiche.modules} moduleParDefaut={module} fermer={() => setFormulaire(null)} termine={termine}
          supprimer={tacheEditee ? () => void supprimer("tache", tacheEditee.id) : undefined} />
      )}
    </>
  );
}
