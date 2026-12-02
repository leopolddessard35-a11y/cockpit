import { useEffect, useState } from "react";
import type { Pont } from "../pont/contrat";
import { Info } from "./Formulaire";

/**
 * Guide de démarrage, affiché tant qu'aucun projet n'existe : vos adresses, vos clients, un projet par client, vos premiers imports.
 * L'ordre est imposé (un projet appartient à un client ; les adresses distinguent mails envoyés et reçus) et chaque étape montre
 * où elle en est.
 */
export function PremiersPas(props: { pont: Pont; ouvrirProfil: () => void; creerClient: () => void; creerProjet: () => void }) {
  const [etat, setEtat] = useState<{ adresses: number; clients: number } | null>(null);
  useEffect(() => {
    let vivant = true;
    props.pont.referentiel()
      .then((r) => vivant && setEtat({ adresses: r.reglages.adresses.length, clients: r.clients.length }))
      .catch(() => vivant && setEtat(null));
    return () => { vivant = false; };
  }, [props.pont]);

  const adresses = etat?.adresses ?? 0;
  const clients = etat?.clients ?? 0;
  const etapes = [
    {
      titre: "Renseigner vos adresses",
      fait: adresses > 0,
      aide: "Vos adresses professionnelles permettent de distinguer les mails que vous envoyez de ceux que vous recevez.",
      info: "Réglages, Profil. À faire une seule fois, avant le premier import.",
      action: <button className={`btn${adresses > 0 ? "" : " btn-primary"}`} onClick={props.ouvrirProfil}>{adresses > 0 ? "Modifier mon profil" : "Renseigner mon profil"}</button>,
    },
    {
      titre: "Ajouter vos clients",
      fait: clients > 0,
      aide: "Un client par organisation (ACF, RSF, GARDP…), avec ses domaines de messagerie pour reconnaître ses mails.",
      info: "Réglages, Clients. Le domaine est la partie après le @ des adresses du client.",
      action: <button className={`btn${clients > 0 ? "" : adresses > 0 ? " btn-primary" : ""}`} onClick={props.creerClient}>{clients > 0 ? `Gérer les clients (${clients})` : "Ajouter un client"}</button>,
    },
    {
      titre: "Créer un projet par client",
      fait: false,
      aide: clients > 0 ? "Choisissez le client, le mode (Run ou Build) et, si besoin, les modules." : "Il faut d'abord au moins un client : passer par l'étape 2.",
      info: "Run : support et évolutions, avec suivi de l'enveloppe. Build : estimé et vendu tel quel. Le planning se construit ensuite dans la fiche du projet.",
      action: <button className={`btn${clients > 0 ? " btn-primary" : ""}`} onClick={props.creerProjet} disabled={clients === 0}>Créer un projet</button>,
    },
    {
      titre: "Importer vos premiers mails et tickets",
      fait: false,
      aide: "Glisser des fichiers .eml, .msg, .ics, .csv ou .xlsx dans la fenêtre, ou coller du texte ou une capture avec Ctrl+V. Rien n'est classé sans votre validation.",
      info: "Boîte d'entrée, Importer. Un export Jira (.csv) crée les tâches et attentes de chaque projet.",
      action: null,
    },
  ];
  const courante = etapes.findIndex((e) => !e.fait);

  return (
    <section className="card" style={{ padding: 24, display: "flex", flexDirection: "column", gap: 20 }} aria-labelledby="h-premiers-pas">
      <div>
        <h2 className="t1" id="h-premiers-pas">Bienvenue dans Cockpit</h2>
        <p className="t4">Quatre étapes, dans cet ordre. Rien ne quitte ce poste : tout est enregistré sur ce PC, chiffré.</p>
      </div>
      <ol className="premiers-pas" style={{ display: "flex", flexDirection: "column", gap: 16, paddingLeft: 20 }}>
        {etapes.map((e, i) => (
          <li key={e.titre} aria-current={i === courante ? "step" : undefined}>
            <p className="strong" style={{ display: "flex", alignItems: "center", gap: 8 }}>
              {e.titre}
              {e.fait && <span className="tag">Fait</span>}
              {i === courante && !e.fait && <span className="tag">À faire maintenant</span>}
              <Info texte={e.info} />
            </p>
            <p className="t4">{e.aide}</p>
            {e.action}
          </li>
        ))}
      </ol>
    </section>
  );
}
