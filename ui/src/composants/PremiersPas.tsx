import { useEffect, useState } from "react";
import type { Pont } from "../pont/contrat";

/**
 * Guide de démarrage, affiché tant qu'aucun projet n'existe : ajouter un client, créer un projet, importer.
 * Un projet appartient toujours à un client : l'ordre des étapes est donc imposé, et dit clairement.
 */
export function PremiersPas(props: { pont: Pont; creerClient: () => void; creerProjet: () => void }) {
  const [clients, setClients] = useState<number | null>(null);
  useEffect(() => {
    let vivant = true;
    props.pont.referentiel().then((r) => vivant && setClients(r.clients.length)).catch(() => vivant && setClients(null));
    return () => { vivant = false; };
  }, [props.pont]);

  const aDesClients = (clients ?? 0) > 0;
  return (
    <section className="card" style={{ padding: 24, display: "flex", flexDirection: "column", gap: 20 }} aria-labelledby="h-premiers-pas">
      <div>
        <h2 className="t1" id="h-premiers-pas">Bienvenue dans Cockpit</h2>
        <p className="t4">Trois étapes pour démarrer. Rien ne quitte ce poste : tout est enregistré sur ce PC, chiffré.</p>
      </div>
      <ol className="premiers-pas" style={{ display: "flex", flexDirection: "column", gap: 16, paddingLeft: 20 }}>
        <li>
          <p className="strong">Ajouter vos clients</p>
          <p className="t4">Un client par organisation (ACF, RSF, GARDP…), avec ses domaines de messagerie pour reconnaître ses mails.</p>
          <button className={`btn${aDesClients ? "" : " btn-primary"}`} onClick={props.creerClient}>
            {aDesClients ? `Gérer les clients (${clients})` : "Ajouter un client"}
          </button>
        </li>
        <li>
          <p className="strong">Créer un projet par client</p>
          <p className="t4">
            {aDesClients
              ? "Choisissez le client, le mode (Run ou Build) et, si besoin, les modules."
              : "Il faut d'abord au moins un client : passer par l'étape 1."}
          </p>
          <button className={`btn${aDesClients ? " btn-primary" : ""}`} onClick={props.creerProjet} disabled={!aDesClients}>Créer un projet</button>
        </li>
        <li>
          <p className="strong">Importer vos premiers mails et tickets</p>
          <p className="t4">Glisser des fichiers .eml, .msg, .ics, .csv ou .xlsx dans la fenêtre, ou coller du texte ou une capture avec Ctrl+V. Rien n'est classé sans votre validation.</p>
        </li>
      </ol>
    </section>
  );
}
