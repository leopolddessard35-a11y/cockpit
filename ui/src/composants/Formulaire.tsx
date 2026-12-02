import { createContext, useContext, useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from "react";
import { ErreurSaisie, type ResultatSaisie } from "../pont/contrat";
import { jourMois } from "../format";
import { Icone } from "./Icones";

/** Erreur affichée sous le champ concerné ; effacée dès que l'utilisateur modifie ce champ. */
const ContexteErreurs = createContext<{ erreurs: Record<string, string>; effacer: (champ: string) => void }>({ erreurs: {}, effacer: () => {} });

/**
 * Info-bulle d'aide discrète : un « ? » à côté du libellé, un texte court au survol ou au clavier (Échap pour fermer).
 * Dit à quoi sert un champ et dans quel ordre agir, sans alourdir l'écran.
 */
export function Info({ texte }: { texte: string }) {
  const id = useId();
  const [ferme, setFerme] = useState(false);
  return (
    <span className="info" onMouseEnter={() => setFerme(false)}>
      <button
        type="button"
        className="info-btn"
        aria-label="Aide"
        aria-describedby={id}
        onFocus={() => setFerme(false)}
        onKeyDown={(e) => { if (e.key === "Escape") { e.stopPropagation(); setFerme(true); } }}
      >?</button>
      <span role="tooltip" id={id} className={`info-bulle${ferme ? " is-ferme" : ""}`}>{texte}</span>
    </span>
  );
}

interface ChampBase {
  id: string;
  /** Nom du champ dans la saisie, pour y rattacher l'erreur renvoyée par l'hôte. */
  champ: string;
  libelle: string;
  aide?: string;
  /** Info-bulle d'aide au démarrage : à quoi sert ce champ, dans quel ordre. */
  info?: string;
}

function Enveloppe({ id, champ, libelle, aide, info, children }: ChampBase & { children: (props: { "aria-invalid": boolean; "aria-describedby"?: string; onInput: () => void }) => ReactNode }) {
  const { erreurs, effacer } = useContext(ContexteErreurs);
  const erreur = erreurs[champ];
  const decrit = [erreur ? `${id}-erreur` : "", aide ? `${id}-aide` : ""].filter(Boolean).join(" ") || undefined;
  return (
    <div className="lbl">
      <div className="lbl-ligne"><label htmlFor={id}>{libelle}</label>{info && <Info texte={info} />}</div>
      {children({ "aria-invalid": !!erreur, "aria-describedby": decrit, onInput: () => effacer(champ) })}
      {aide && <span id={`${id}-aide`} className="t4">{aide}</span>}
      {erreur && <span id={`${id}-erreur`} className="champ-erreur" role="alert">{erreur}</span>}
    </div>
  );
}

export function ChampTexte(props: ChampBase & { valeur: string; changer: (v: string) => void; type?: "text" | "url" | "date" | "number"; min?: number; step?: number; requis?: boolean }) {
  return (
    <Enveloppe {...props}>
      {(a11y) => (
        <input
          id={props.id}
          className="inp"
          type={props.type ?? "text"}
          min={props.min}
          step={props.step}
          required={props.requis}
          value={props.valeur}
          onChange={(e) => {
            a11y.onInput();
            props.changer(e.target.value);
          }}
          aria-invalid={a11y["aria-invalid"]}
          aria-describedby={a11y["aria-describedby"]}
        />
      )}
    </Enveloppe>
  );
}

export function ChampChoix(props: ChampBase & { valeur: string; changer: (v: string) => void; options: { valeur: string; libelle: string; desactivee?: boolean }[] }) {
  return (
    <Enveloppe {...props}>
      {(a11y) => (
        <select
          id={props.id}
          className="sel"
          value={props.valeur}
          onChange={(e) => {
            a11y.onInput();
            props.changer(e.target.value);
          }}
          aria-invalid={a11y["aria-invalid"]}
          aria-describedby={a11y["aria-describedby"]}
        >
          {props.options.map((o) => (
            <option key={o.valeur} value={o.valeur} disabled={o.desactivee}>{o.libelle}</option>
          ))}
        </select>
      )}
    </Enveloppe>
  );
}

export function CaseACocher({ id, libelle, coche, changer, aide }: { id: string; libelle: string; coche: boolean; changer: (v: boolean) => void; aide?: string }) {
  return (
    <label className="chk" htmlFor={id}>
      <input id={id} type="checkbox" checked={coche} onChange={(e) => changer(e.target.checked)} />
      <span>{libelle}{aide && <span className="t4"> · {aide}</span>}</span>
    </label>
  );
}

/** Nombre saisi en français (« 7,5 ») ; NaN si vide ou illisible. */
export const lireNombre = (texte: string) => (texte.trim() === "" ? NaN : Number(texte.replace(",", ".").replace(/\s/g, "")));

/**
 * Formulaire dans un panneau latéral (CDC §10) : Échap ou « Fermer » pour sortir, Entrée pour enregistrer,
 * erreurs sous les champs, avertissement « jour non ouvré » avec ses deux choix (CDC §16).
 */
export function PanneauFormulaire(props: {
  titre: string;
  sousTitre?: string;
  libelleEnregistrer?: string;
  fermer: () => void;
  /** Envoie la saisie ; confirmer = garder une date non ouvrée ; date = date proposée retenue. */
  enregistrer: (options: { confirmer: boolean; date?: string }) => Promise<ResultatSaisie>;
  apresEnregistrement: (resultat: ResultatSaisie) => void;
  supprimer?: () => void;
  children: ReactNode;
}) {
  const [erreurs, setErreurs] = useState<Record<string, string>>({});
  const [general, setGeneral] = useState<string | null>(null);
  const [avertissement, setAvertissement] = useState<ResultatSaisie | null>(null);
  const [envoi, setEnvoi] = useState(false);
  const titre = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    const precedent = document.activeElement as HTMLElement | null;
    titre.current?.parentElement?.parentElement?.querySelector<HTMLElement>("input, select")?.focus();
    const echap = (e: KeyboardEvent) => e.key === "Escape" && props.fermer();
    window.addEventListener("keydown", echap);
    return () => {
      window.removeEventListener("keydown", echap);
      precedent?.focus?.();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const envoyer = async (options: { confirmer: boolean; date?: string }) => {
    setEnvoi(true);
    setGeneral(null);
    try {
      const resultat = await props.enregistrer(options);
      if (!resultat.enregistre && resultat.avertissement) {
        setAvertissement(resultat);
        return;
      }
      setAvertissement(null);
      props.apresEnregistrement(resultat);
    } catch (e) {
      if (e instanceof ErreurSaisie && e.champ) setErreurs({ [e.champ]: e.message });
      else setGeneral(e instanceof Error ? e.message : "L'enregistrement n'a pas abouti. Réessayer.");
    } finally {
      setEnvoi(false);
    }
  };

  const soumettre = (e: FormEvent) => {
    e.preventDefault();
    void envoyer({ confirmer: false });
  };

  return (
    <aside className="panel" aria-label={props.titre}>
      <div className="rel-head">
        <div>
          <h2 className="t2" ref={titre}>{props.titre}</h2>
          {props.sousTitre && <p className="t4">{props.sousTitre}</p>}
        </div>
        <button className="btn btn-icon btn-quiet tip tip-r" onClick={props.fermer} aria-label="Fermer le panneau" data-tip="Fermer (Échap)">
          <Icone nom="close" />
        </button>
      </div>
      <ContexteErreurs.Provider value={{ erreurs, effacer: (champ) => setErreurs((x) => ({ ...x, [champ]: "" })) }}>
        <form className="formulaire" onSubmit={soumettre} noValidate>
          {props.children}
          {general && <p className="champ-erreur" role="alert">{general}</p>}
          {avertissement && (
            <div className="avertissement" role="alert">
              <p>{avertissement.avertissement}</p>
              <div className="rel-actions">
                <button type="button" className="btn btn-primary" onClick={() => void envoyer({ confirmer: true, date: avertissement.dateProposee! })}>
                  Ramener au {jourMois(avertissement.dateProposee!)}
                </button>
                <button type="button" className="btn" onClick={() => void envoyer({ confirmer: true })}>Garder la date</button>
              </div>
            </div>
          )}
          <div className="rel-actions" style={{ marginTop: 8 }}>
            <button type="submit" className="btn btn-primary" disabled={envoi}>{props.libelleEnregistrer ?? "Enregistrer"}</button>
            <button type="button" className="btn" onClick={props.fermer}>Annuler</button>
            {props.supprimer && (
              <button type="button" className="btn btn-quiet" style={{ marginLeft: "auto" }} onClick={props.supprimer}>Supprimer</button>
            )}
          </div>
        </form>
      </ContexteErreurs.Provider>
    </aside>
  );
}
