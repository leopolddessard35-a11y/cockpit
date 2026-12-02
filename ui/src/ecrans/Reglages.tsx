import { BrancherOutlook } from "../composants/BrancherOutlook";
import { Sauvegardes } from "../composants/Sauvegardes";
import { useCallback, useEffect, useState } from "react";
import type { EntiteSupprimable, Pont, Referentiel, ResultatSaisie } from "../pont/contrat";
import { jourMois } from "../format";
import { useNotifier } from "../composants/Notifications";
import { FormulaireAbsence, FormulaireClient, FormulaireProfil } from "../composants/Formulaires";

type Onglet = "profil" | "calendrier" | "clients" | "projets" | "regles" | "imports" | "outlook" | "sauvegardes";
const ONGLETS: [Onglet, string][] = [
  ["profil", "Profil"], ["calendrier", "Calendrier et congés"], ["clients", "Clients"], ["projets", "Projets"], ["regles", "Règles de classement"], ["imports", "Imports"], ["outlook", "Outlook"], ["sauvegardes", "Sauvegardes"],
];
const STATUTS = { actif: "Actif", termine: "Terminé", archive: "Archivé" } as const;

/** Réglages : profil, calendrier et congés, clients, projets, règles de classement, journal des imports. */
export function Reglages({ pont, aujourdhui, ouvrirFiche, synchroniser, ongletInitial = "profil" }: {
  pont: Pont; aujourdhui: string; ouvrirFiche: (id: string) => void; synchroniser: () => Promise<void>; ongletInitial?: Onglet;
}) {
  const notifier = useNotifier();
  const [ref, setRef] = useState<Referentiel | null>(null);
  const [onglet, setOnglet] = useState<Onglet>(ongletInitial);
  const [formulaire, setFormulaire] = useState<{ type: "profil" | "client" | "absence"; id: string | null } | null>(null);

  const charger = useCallback(() => {
    pont.referentiel().then(setRef).catch(() => notifier("Les réglages n'ont pas pu être chargés. Réessayer."));
  }, [pont, notifier]);
  useEffect(() => {
    charger();
    return pont.abonner(() => charger());
  }, [pont, charger]);

  const termine = (r: ResultatSaisie) => {
    setFormulaire(null);
    notifier(r.message);
  };
  const executer = async (fn: () => Promise<ResultatSaisie>, annuler?: () => void) => {
    try {
      const r = await fn();
      setFormulaire(null);
      notifier(r.message, annuler);
    } catch (e) {
      notifier(e instanceof Error ? e.message : "L'action n'a pas abouti. Réessayer.");
    }
  };
  const supprimer = (entite: EntiteSupprimable, id: string) =>
    executer(() => pont.executer({ type: "supprimer", entite, id }), () => void pont.executer({ type: "restaurer", entite, id }));

  if (!ref) return null;
  const r = ref.reglages;
  const projetsActifs = ref.projets.filter((p) => p.statut === "actif");

  return (
    <>
      <div className="tabs" role="tablist" aria-label="Sections des réglages">
        {ONGLETS.map(([id, libelle]) => (
          <button key={id} className={`tab${onglet === id ? " is-on" : ""}`} role="tab" aria-selected={onglet === id} onClick={() => setOnglet(id)}>{libelle}</button>
        ))}
      </div>

      {onglet === "profil" && (
        <section className="kv" aria-label="Profil">
          <div className="card"><p className="t4">Nom</p><p>{r.nom || "Non renseigné"}</p></div>
          <div className="card"><p className="t4">Adresses d'expédition</p><p>{r.adresses.length ? r.adresses.join(", ") : "Aucune : les mails envoyés ne seront pas reconnus."}</p></div>
          <div className="card" style={{ alignItems: "flex-start" }}>
            <p className="t4">Ces informations restent sur ce poste.</p>
            <button className="btn btn-primary" onClick={() => setFormulaire({ type: "profil", id: null })}>Modifier le profil</button>
          </div>
        </section>
      )}

      {onglet === "calendrier" && (
        <>
          <section className="card" style={{ display: "flex", flexDirection: "column", gap: 8, alignItems: "flex-start" }} aria-label="Options du calendrier">
            <p>Semaine du lundi au vendredi, 11 jours fériés français calculés sur le poste.</p>
            <p className="t4">Lundi de Pentecôte : {r.lundiPentecoteTravaille ? "travaillé" : "férié"} · Fériés d'Alsace-Moselle : {r.feriesAlsaceMoselle ? "oui" : "non"}</p>
            <button className="btn" onClick={() => setFormulaire({ type: "profil", id: null })}>Modifier les options</button>
          </section>
          <section className="sec" aria-labelledby="h-conges">
            <div className="sec-head">
              <h2 className="t2" id="h-conges">Congés et absences</h2>
              <button className="btn btn-primary" onClick={() => setFormulaire({ type: "absence", id: null })}>Saisir un congé</button>
            </div>
            {r.absences.length === 0 ? <p className="t4">Aucune absence saisie.</p> : (
              <div className="card" style={{ padding: "4px 16px" }}>
                <ul className="list">
                  {r.absences.map((a) => (
                    <li key={a.id} className="row" style={{ gridTemplateColumns: "minmax(0,1fr) auto" }}>
                      <span>{a.libelle}</span>
                      <button className="btn btn-quiet" onClick={() => setFormulaire({ type: "absence", id: a.id })} aria-label={`Modifier ${a.libelle}`}>Modifier</button>
                    </li>
                  ))}
                </ul>
              </div>
            )}
          </section>
        </>
      )}

      {onglet === "clients" && (
        <section className="sec" aria-labelledby="h-clients">
          <div className="sec-head">
            <h2 className="t2" id="h-clients">{ref.clients.length} client{ref.clients.length > 1 ? "s" : ""}</h2>
            <button className="btn btn-primary" onClick={() => setFormulaire({ type: "client", id: null })}>Ajouter un client</button>
          </div>
          <div className="card tbl-wrap" style={{ padding: 0 }}>
            <table>
              <thead><tr><th scope="col">Client</th><th scope="col" style={{ textAlign: "left" }}>Domaines</th><th scope="col">Poids</th><th scope="col">Délai de relance</th><th scope="col">Projets</th><th scope="col"><span style={{ position: "absolute", left: -9999 }}>Actions</span></th></tr></thead>
              <tbody>
                {ref.clients.map((c) => (
                  <tr key={c.id}>
                    <td>{c.nom}</td><td className="td-l t4">{c.domaines.join(", ") || "aucun"}</td><td className="mono">{c.poids}</td>
                    <td className="mono">{c.delaiRelance} j</td><td className="mono">{c.projets}</td>
                    <td><button className="btn btn-quiet" onClick={() => setFormulaire({ type: "client", id: c.id })} aria-label={`Modifier ${c.nom}`}>Modifier</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      )}

      {onglet === "projets" && (
        <section className="card" style={{ padding: "4px 16px" }} aria-label="Tous les projets">
          <ul className="list">
            {ref.projets.map((p) => (
              <li key={p.id} className="row">
                <span><button className="link" style={{ color: "var(--text)" }} onClick={() => ouvrirFiche(p.id)}>{p.nom}</button><br /><span className="t4">{p.client}</span></span>
                <span className="tag">{p.mode === "run" ? "Run · " : p.mode === "build" ? "Build · " : ""}{STATUTS[p.statut]}</span>
                <button className="btn btn-quiet" onClick={() => ouvrirFiche(p.id)}>Ouvrir la fiche</button>
              </li>
            ))}
          </ul>
        </section>
      )}

      {onglet === "regles" && (
        <section className="sec" aria-labelledby="h-regles">
          <div className="sec-head">
            <h2 className="t2" id="h-regles">Règles apprises</h2>
            <span className="t4">Créées quand vous corrigez le projet proposé dans la boîte d'entrée</span>
          </div>
          {ref.regles.length === 0 ? <p className="t4">Aucune règle pour l'instant.</p> : (
            <div className="card" style={{ padding: "4px 16px" }}>
              <ul className="list">
                {ref.regles.map((g) => (
                  <li key={g.id} className="row" style={{ gridTemplateColumns: "minmax(0,1fr) minmax(160px,240px) auto" }}>
                    <span>{g.type === "expediteur" ? "Expéditeur" : g.type === "domaine" ? "Domaine" : "Mot-clé"} <span className="strong">{g.valeur}</span></span>
                    <select className="sel" aria-label={`Projet proposé pour ${g.valeur}`} value={g.projetId}
                      onChange={(e) => void executer(() => pont.executer({ type: "regle.modifier", id: g.id, projetId: e.target.value }))}>
                      {projetsActifs.map((p) => <option key={p.id} value={p.id}>{p.nom}</option>)}
                    </select>
                    <button className="btn btn-quiet" onClick={() => void supprimer("regle", g.id)} aria-label={`Supprimer la règle ${g.valeur}`}>Supprimer</button>
                  </li>
                ))}
              </ul>
            </div>
          )}
        </section>
      )}

      {onglet === "imports" && (
        <section className="sec" aria-labelledby="h-imports">
          <div className="sec-head">
            <h2 className="t2" id="h-imports">Journal des imports</h2>
            <span className="t4">Chaque import reste annulable en bloc pendant 30 jours</span>
          </div>
          <div className="card" style={{ padding: "4px 16px" }}>
            <ul className="list">
              {ref.imports.map((i) => (
                <li key={i.id} className="row">
                  <span><span className="strong">{i.nomFichier}</span><br /><span className="t4">{jourMois(i.date.slice(0, 10))} à {i.date.slice(11, 13)} h {i.date.slice(14, 16)} · {i.compteRendu}</span></span>
                  <span className="tag">{i.annule ? "Annulé" : i.annulable ? "Annulable" : "Plus de 30 jours"}</span>
                  {i.annulable ? (
                    <button className="btn" onClick={() => void executer(() => pont.executer({ type: "import.annuler", id: i.id }))}>Annuler l'import</button>
                  ) : <span />}
                </li>
              ))}
            </ul>
          </div>
        </section>
      )}

      {onglet === "outlook" && <BrancherOutlook pont={pont} synchroniser={synchroniser} />}
      {onglet === "sauvegardes" && <Sauvegardes pont={pont} />}

      {formulaire?.type === "profil" && <FormulaireProfil pont={pont} reglages={r} fermer={() => setFormulaire(null)} termine={termine} />}
      {formulaire?.type === "client" && (() => {
        const client = ref.clients.find((c) => c.id === formulaire.id) ?? null;
        return <FormulaireClient pont={pont} client={client} fermer={() => setFormulaire(null)} termine={termine}
          supprimer={client ? () => void supprimer("client", client.id) : undefined} />;
      })()}
      {formulaire?.type === "absence" && (() => {
        const absence = r.absences.find((a) => a.id === formulaire.id) ?? null;
        return <FormulaireAbsence pont={pont} absence={absence} aujourdhui={aujourdhui} fermer={() => setFormulaire(null)} termine={termine}
          supprimer={absence ? () => void supprimer("absence", absence.id) : undefined} />;
      })()}
    </>
  );
}
