import { useState } from "react";
import type { ProjetResume, Relance } from "../pont/contrat";
import { jourMois } from "../format";
import { Icone } from "./Icones";
import { BadgeSante } from "./Sante";

/**
 * Carte de relance (CDC §7) : raison en une phrase, score jamais caché, brouillon prêt.
 * Aucun envoi : l'utilisateur copie le brouillon ou l'ouvre dans Outlook, relit et envoie lui-même.
 */
export function CarteRelance(props: {
  relance: Relance;
  projet: ProjetResume;
  detail: boolean;
  copier: (texte: string) => Promise<boolean>;
  ouvrirOutlook: () => void;
  reporter: (jours: 1 | 3 | 7) => void;
  recue: () => void;
}) {
  const { relance: r, projet: p } = props;
  const [brouillonOuvert, setBrouillonOuvert] = useState(false);
  const [copie, setCopie] = useState(false);
  const ouvert = brouillonOuvert || props.detail;
  const s = r.score;
  const total = s.echeance + s.anciennete + s.sante + s.client;

  return (
    <article className="card rel" aria-label={`Relance ${p.client}`}>
      <div className="rel-head">
        <div>
          <p className="t2">{p.client}</p>
          <p className="t4">{p.nom} · {r.contact}</p>
        </div>
        <BadgeSante sante={p.sante} aDroite />
      </div>
      <p className="rel-why">{r.raison}</p>
      <p className="t4">
        Dernier échange : {jourMois(r.envoyeLe)} · attente de {r.joursAttente} jours ouvrés · {r.niveau} ({r.relancesFaites} déjà envoyée{r.relancesFaites > 1 ? "s" : ""}) · score {total}
      </p>
      {props.detail && (
        <div className="score" aria-label="Détail du score de priorité">
          <div><b className="mono">{s.echeance}<span className="t4"> / 40</span></b><span className="t4">Échéance</span></div>
          <div><b className="mono">{s.anciennete}<span className="t4"> / 25</span></b><span className="t4">Ancienneté</span></div>
          <div><b className="mono">{s.sante}<span className="t4"> / 20</span></b><span className="t4">Santé</span></div>
          <div><b className="mono">{s.client}<span className="t4"> / 15</span></b><span className="t4">Poids client</span></div>
        </div>
      )}
      {ouvert && <pre className="draft">{r.brouillon}</pre>}
      <div className="rel-actions">
        <button
          className="btn btn-primary"
          onClick={async () => {
            if (await props.copier(r.brouillon)) {
              setCopie(true);
              setTimeout(() => setCopie(false), 2000);
            }
          }}
        >
          <Icone nom="copy" />
          {copie ? "Brouillon copié" : "Copier le brouillon"}
        </button>
        <button className="btn" onClick={props.ouvrirOutlook}>
          <Icone nom="ext" />
          Ouvrir dans Outlook
        </button>
        {!props.detail && (
          <button className="btn btn-quiet" aria-expanded={ouvert} onClick={() => setBrouillonOuvert(!brouillonOuvert)}>
            {ouvert ? "Masquer le brouillon" : "Voir le brouillon"}
          </button>
        )}
      </div>
      <div className="rel-snooze">
        <span className="t4" style={{ display: "inline-flex", gap: 8, alignItems: "center" }}>
          <Icone nom="clock" petite />
          Reporter de
        </span>
        <button className="btn" onClick={() => props.reporter(1)}>1 jour</button>
        <button className="btn" onClick={() => props.reporter(3)}>3 jours</button>
        <button className="btn" onClick={() => props.reporter(7)}>7 jours</button>
        <button className="btn btn-quiet" style={{ marginLeft: "auto" }} onClick={props.recue}>
          <Icone nom="check" />
          Marquer comme reçu
        </button>
      </div>
    </article>
  );
}
