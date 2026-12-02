import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import type { VueBoite } from "../pont/contrat";
import { jourMois } from "../format";
import { FORMATS_ACCEPTES } from "../fichiers";
import { Icone, type NomIcone } from "../composants/Icones";

const ICONES: Record<string, NomIcone> = {
  "Mail reçu": "mail", "Mail envoyé": "send", Capture: "image", Tableur: "table", Document: "copy", Réunion: "meeting", "Texte collé": "copy", "Synthèse Claude": "copy",
};

/** Éléments affichés à la fois : une grosse archive peut en laisser des milliers à valider. */
const PAGE = 50;

/**
 * Boîte d'entrée (CDC §3, §10) : l'application propose, l'utilisateur valide d'un geste.
 * Entrée valide, Tab passe au suivant, Retour arrière annule le dernier classement.
 */
export function BoiteEntree(props: {
  vue: VueBoite;
  /** Affiche les mails d'avant le mois dernier plutôt que ceux du mois et du mois dernier. */
  archives: boolean;
  basculerArchives: (archives: boolean) => void;
  traites: number;
  importer: (fichiers: FileList | File[]) => void;
  importerArchive: () => void;
  valider: (id: string, projetId: string, attente: boolean) => Promise<void>;
  ignorer: (id: string) => Promise<void>;
  annulerDernier: () => void;
  rangerSurs: () => Promise<void>;
  annulerRangement: () => Promise<void>;
}) {
  const { vue, archives } = props;
  const [choix, setChoix] = useState<Record<string, string>>({});
  const [attentes, setAttentes] = useState<Record<string, boolean>>({});
  const [survol, setSurvol] = useState(false);
  const [limite, setLimite] = useState(PAGE);
  const [occupe, setOccupe] = useState(false);
  const [courant, setCourant] = useState<string | null>(vue.elements[0]?.id ?? null);
  const liste = useRef<HTMLUListElement>(null);
  const selecteur = useRef<HTMLInputElement>(null);
  const selecteurDossier = useRef<HTMLInputElement>(null);
  const aFocaliser = useRef<string | null>(null);

  // Après un traitement, le focus passe à l'élément suivant.
  useEffect(() => {
    const id = aFocaliser.current;
    if (!id) return;
    aFocaliser.current = null;
    liste.current?.querySelector<HTMLElement>(`[data-element="${id}"]`)?.focus();
  }, [vue]);

  const projetDe = (id: string, propose: string | null) => choix[id] ?? propose ?? "";
  const suivant = (id: string) => {
    const ids = vue.elements.map((e) => e.id);
    const i = ids.indexOf(id);
    return ids[i + 1] ?? ids[i - 1] ?? null;
  };

  const valider = async (id: string) => {
    const element = vue.elements.find((e) => e.id === id);
    if (!element) return;
    const projet = projetDe(id, element.projetPropose);
    if (!projet) {
      liste.current?.querySelector<HTMLSelectElement>(`#projet-${id}`)?.focus();
      return;
    }
    aFocaliser.current = suivant(id);
    await props.valider(id, projet, attentes[id] ?? element.attenteProposee);
  };

  const ignorer = async (id: string) => {
    aFocaliser.current = suivant(id);
    await props.ignorer(id);
  };

  const touche = (e: KeyboardEvent<HTMLUListElement>) => {
    const cible = e.target as HTMLElement;
    const surLigne = cible.classList.contains("in-row");
    if (e.key === "Backspace" && (surLigne || cible.tagName === "BUTTON")) {
      e.preventDefault();
      props.annulerDernier();
      return;
    }
    if (!surLigne) return;
    const id = cible.dataset.element!;
    if (e.key === "Enter") {
      e.preventDefault();
      void valider(id);
    } else if (e.key === "Tab" && !e.shiftKey) {
      const lignes = Array.from(e.currentTarget.querySelectorAll<HTMLElement>(".in-row"));
      const i = lignes.indexOf(cible);
      if (i > -1 && i < lignes.length - 1) {
        e.preventDefault();
        lignes[i + 1]!.focus();
      }
    }
  };

  return (
    <>
      <section
        className={`drop${survol ? " on" : ""}`}
        aria-label="Zone de dépôt"
        onDragOver={(e) => {
          e.preventDefault();
          e.stopPropagation();
          setSurvol(true);
        }}
        onDragLeave={() => setSurvol(false)}
        onDrop={(e) => {
          e.preventDefault();
          e.stopPropagation();
          setSurvol(false);
          if (e.dataTransfer.files.length) props.importer(e.dataTransfer.files);
        }}
      >
        <Icone nom="upload" className="ico-l" />
        <p className="t2">Déposer des mails, captures ou fichiers ici</p>
        <p className="t4">Formats acceptés : .msg, .eml, .ics, .png, .jpg, .csv, .xlsx, et .docx ou .pdf pour les devis et les PV. Vous pouvez aussi importer un dossier entier, ou coller une capture ou un texte avec Ctrl+V. Une archive Outlook (.pst) s'importe par le bouton dédié.</p>
        <div style={{ display: "flex", gap: 8, marginTop: 8, flexWrap: "wrap", justifyContent: "center" }}>
          <button className="btn btn-primary" onClick={() => selecteur.current?.click()}>Importer</button>
          <button className="btn" onClick={() => selecteurDossier.current?.click()}>Importer un dossier</button>
          <button className="btn" onClick={props.importerArchive}>Importer une archive Outlook (.pst)</button>
        </div>
        <input
          ref={selecteurDossier}
          id="selecteur-dossier"
          type="file"
          multiple
          {...{ webkitdirectory: "" }}
          hidden
          aria-label="Choisir un dossier à importer"
          onChange={(e) => {
            if (e.target.files?.length) props.importer(e.target.files);
            e.target.value = "";
          }}
        />
        <input
          ref={selecteur}
          id="selecteur-fichiers"
          type="file"
          multiple
          accept={FORMATS_ACCEPTES}
          hidden
          aria-label="Choisir des fichiers à importer"
          onChange={(e) => {
            if (e.target.files?.length) props.importer(e.target.files);
            e.target.value = "";
          }}
        />
      </section>

      {vue.elements.length === 0 && (
        <div className="card empty">
          <p className="t2">Rien à classer</p>
          <p className="t4">Tout est rangé. Importez les mails du matin pour mettre à jour Aujourd'hui.</p>
          <button className="btn btn-primary" onClick={() => selecteur.current?.click()}>Importer</button>
        </div>
      )}

      {(vue.archives > 0 || archives) && (
        <div className="tabs" role="tablist" aria-label="Mails à valider">
          <button className={`tab${!archives ? " is-on" : ""}`} role="tab" aria-selected={!archives} onClick={() => props.basculerArchives(false)}>Mois en cours et mois dernier</button>
          <button className={`tab${archives ? " is-on" : ""}`} role="tab" aria-selected={archives} onClick={() => props.basculerArchives(true)}>Archives à trier ({vue.archives})</button>
        </div>
      )}

      {(vue.surs > 0 || vue.rangesAutomatiquement > 0) && (
        <div className="banner" role="status">
          <span className="t4">
            {vue.surs > 0 && <>
              <b>{vue.surs} {vue.surs > 1 ? "mails sont" : "mail est"}</b> rattachable{vue.surs > 1 ? "s" : ""} à coup sûr ou presque (projet entre crochets, ticket Jira, fil, domaine du client). Les ranger d'un coup crée aussi les tâches des demandes du mois ; les archives sont rangées sans action.{" "}
            </>}
            {vue.rangesAutomatiquement > 0 && <>{vue.rangesAutomatiquement} {vue.rangesAutomatiquement > 1 ? "mails rangés" : "mail rangé"} automatiquement, annulable{vue.rangesAutomatiquement > 1 ? "s" : ""} en bloc.</>}
          </span>
          <span style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
            {vue.surs > 0 && (
              <button className="btn btn-primary" disabled={occupe} onClick={() => { setOccupe(true); void props.rangerSurs().finally(() => setOccupe(false)); }}>
                Ranger les {vue.surs} mails
              </button>
            )}
            {vue.rangesAutomatiquement > 0 && (
              <button className="btn" disabled={occupe} onClick={() => { setOccupe(true); void props.annulerRangement().finally(() => setOccupe(false)); }}>
                <Icone nom="undo" />
                Annuler le rangement automatique
              </button>
            )}
          </span>
        </div>
      )}

      {vue.elements.length > 0 && (
        <>
          <div className="sec-head">
            <h2 className="t2">À valider</h2>
            <span className="t4"><kbd>Entrée</kbd> valide · <kbd>Tab</kbd> passe au suivant · <kbd>Retour arrière</kbd> annule le dernier classement</span>
          </div>
          <ul className="in-list" ref={liste} onKeyDown={touche}>
            {vue.elements.slice(0, limite).map((el) => {
              const projet = projetDe(el.id, el.projetPropose);
              const corrige = !!el.projetPropose && projet !== el.projetPropose;
              return (
                <li
                  key={el.id}
                  className={`in-row${courant === el.id ? " cur" : ""}`}
                  tabIndex={0}
                  data-element={el.id}
                  aria-label={`${el.type} : ${el.titre}`}
                  onFocus={(e) => e.target === e.currentTarget && setCourant(el.id)}
                >
                  <div>
                    <div className="in-head">
                      <span className="in-ico" aria-hidden="true"><Icone nom={ICONES[el.type] ?? "inbox"} /></span>
                      <div style={{ minWidth: 0 }}>
                        <p className="strong">{el.titre}</p>
                        <p className="t4">
                          {el.type} · {el.de}{el.date ? ` · ${jourMois(el.date)}` : ""}
                          {el.nature && <> · <span className="pill">{el.nature}</span></>}
                          {el.tickets.slice(0, 3).map((t) => <span key={t} className="pill mono" style={{ marginLeft: 4 }}>{t}</span>)}
                        </p>
                      </div>
                    </div>
                    <p className="extract t4">{el.extrait}</p>
                  </div>
                  <div style={{ display: "flex", flexDirection: "column", gap: 12 }}>
                    <label className="lbl" htmlFor={`projet-${el.id}`}>
                      {el.projetPropose ? "Projet proposé" : "Projet"}
                      <select
                        id={`projet-${el.id}`}
                        className="sel"
                        value={projet}
                        onChange={(e) => setChoix({ ...choix, [el.id]: e.target.value })}
                      >
                        {!projet && <option value="">Choisir un projet…</option>}
                        {vue.projets.map((p) => <option key={p.id} value={p.id}>{p.nom}</option>)}
                      </select>
                    </label>
                    <p className="t4">{corrige ? "Correction : une règle sera créée à la validation, pour proposer ce projet la prochaine fois." : el.raison}</p>
                    <div>
                      <p className="t4">Actions suggérées</p>
                      <ul className="acts">{el.actions.map((a) => <li key={a.libelle}>{a.libelle}</li>)}</ul>
                    </div>
                    {el.estEnvoye && (
                      <label className="chk">
                        <input
                          type="checkbox"
                          id={`attente-${el.id}`}
                          checked={attentes[el.id] ?? el.attenteProposee}
                          onChange={() => setAttentes({ ...attentes, [el.id]: !(attentes[el.id] ?? el.attenteProposee) })}
                        />
                        <span>J'attends une réponse<span className="t4"> · {el.indiceAttente}</span></span>
                      </label>
                    )}
                    <div className="in-btns" style={{ marginTop: 0 }}>
                      <button className="btn btn-primary" onClick={() => void valider(el.id)} disabled={!projet}>Valider</button>
                      <button className="btn" onClick={() => void ignorer(el.id)}>Ignorer</button>
                    </div>
                  </div>
                </li>
              );
            })}
          </ul>
          {vue.elements.length > limite && (
            <div className="banner">
              <span className="t4">{limite} éléments affichés sur {vue.total}. Les plus récents sont en premier.</span>
              <button className="btn" onClick={() => setLimite((n) => n + PAGE)}>Afficher {Math.min(PAGE, vue.elements.length - limite)} de plus</button>
            </div>
          )}
          {vue.total > vue.elements.length && vue.elements.length <= limite && (
            <div className="banner" role="status">
              <span className="t4">
                Les {vue.elements.length} plus récents sur {vue.total} sont chargés. Valider, ranger ou ignorer ceux-ci fait apparaître les suivants ; « Ranger les mails » et les réglages de rangement automatique traitent aussi les plus anciens.
              </span>
            </div>
          )}
        </>
      )}

      {vue.classes > 0 && (
        <p className="t4" role="note">
          Taux de corrections : {Math.round((vue.corriges / vue.classes) * 100)} % ({vue.corriges} projet{vue.corriges > 1 ? "s" : ""} changé{vue.corriges > 1 ? "s" : ""} sur {vue.classes} classements validés à la main).
          {vue.classes >= 20 && vue.corriges / vue.classes > 0.2 ? " Les propositions se trompent souvent : ajouter le nom du projet entre crochets, ou des mots-clés, dans les projets." : ""}
        </p>
      )}

      {props.traites > 0 && (
        <div className="banner">
          <span className="t4">
            {props.traites} élément{props.traites > 1 ? "s" : ""} traité{props.traites > 1 ? "s" : ""} depuis l'ouverture. Chaque import reste annulable en bloc pendant 30 jours.
          </span>
          <button className="btn" onClick={props.annulerDernier}>
            <Icone nom="undo" />
            Annuler le dernier classement
          </button>
        </div>
      )}
    </>
  );
}
