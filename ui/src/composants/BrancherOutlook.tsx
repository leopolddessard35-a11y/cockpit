import { useCallback, useEffect, useState } from "react";
import type { EtatOutlook, Pont } from "../pont/contrat";
import { Info } from "./Formulaire";
import { useNotifier } from "./Notifications";

const ETAPES = [
  "Cliquer sur « Copier la macro » ci-dessous.",
  "Dans Outlook classique : Alt+F11 ouvre l'éditeur de macros. À gauche, développer « Project1 » puis « Microsoft Outlook Objects », double-cliquer sur « ThisOutlookSession ».",
  "Coller la macro dans la fenêtre de droite (Ctrl+V), enregistrer (Ctrl+S) et fermer l'éditeur.",
  "Relancer Outlook. Si Outlook demande d'activer les macros, accepter : sans cela, rien n'est envoyé à Cockpit.",
  "Pour reprendre les mails du mois dernier et du mois en cours déjà reçus : dans Outlook, Alt+F8, choisir « CockpitRattraper », Exécuter. Ensuite, chaque mail reçu ou envoyé arrive seul.",
];

/**
 * Brancher Outlook (macro) : chaque mail reçu ou envoyé est enregistré par Outlook dans le dossier de dépôt de Cockpit, qui le trie.
 * Tout reste sur le PC : la macro n'ouvre aucune connexion. Cet écran donne la macro, les étapes et l'état du branchement.
 */
export function BrancherOutlook({ pont, synchroniser }: { pont: Pont; synchroniser: () => Promise<void> }) {
  const notifier = useNotifier();
  const [etat, setEtat] = useState<EtatOutlook | null>(null);
  const [occupe, setOccupe] = useState(false);
  const charger = useCallback(() => {
    pont.etatOutlook().then(setEtat).catch(() => notifier("L'état d'Outlook n'a pas pu être lu. Réessayer."));
  }, [pont, notifier]);
  useEffect(() => {
    charger();
    return pont.abonner((e) => { if (e.type === "depot.importe" || e.type === "boite.modifiee") charger(); });
  }, [pont, charger]);

  const copier = async () => {
    try {
      const { texte } = await pont.macroOutlook();
      await navigator.clipboard.writeText(texte);
      notifier("Macro copiée : la coller dans ThisOutlookSession (étape 3).");
    } catch {
      notifier("Le presse-papiers n'est pas accessible. Utiliser « Enregistrer la macro en fichier », puis l'ouvrir et la copier à la main.");
    }
  };
  const enregistrer = async () => {
    try {
      notifier((await pont.enregistrerMacro()).message);
    } catch (e) {
      notifier(e instanceof Error ? e.message : "La macro n'a pas pu être enregistrée. Réessayer.");
    }
  };

  const dernier = etat?.dernierRecu ? `${etat.dernierRecu.slice(8, 10)}/${etat.dernierRecu.slice(5, 7)} à ${etat.dernierRecu.slice(11, 13)} h ${etat.dernierRecu.slice(14, 16)}` : null;
  return (
    <section className="sec" aria-labelledby="h-outlook">
      <div className="sec-head">
        <h2 className="t2" id="h-outlook" style={{ display: "flex", alignItems: "center", gap: 8 }}>
          Brancher Outlook
          <Info texte="Une petite macro Outlook enregistre chaque mail reçu ou envoyé dans un dossier de votre PC. Cockpit le lit, le trie et le range. Rien ne passe par Internet et la macro ne contient aucun mot de passe. Elle demande Outlook classique et que les macros soient autorisées par votre DSI." />
        </h2>
        <span className="t4">{etat?.macroDetectee ? "Branché" : "Pas encore branché"}</span>
      </div>

      <div className="card" style={{ padding: 16, display: "flex", flexDirection: "column", gap: 12 }}>
        {etat && (
          <p className="t4" role="status">
            Dossier surveillé : <span className="mono">{etat.dossier}</span><br />
            {dernier ? <>Dernier mail reçu d'Outlook : {dernier}.</> : <>Aucun mail reçu d'Outlook pour l'instant.</>}
            {etat.enAttente > 0 && <> {etat.enAttente} fichier{etat.enAttente > 1 ? "s" : ""} en attente.</>}
            {etat.illisibles > 0 && <> {etat.illisibles} fichier{etat.illisibles > 1 ? "s" : ""} illisible{etat.illisibles > 1 ? "s" : ""} (dossier « Illisibles »).</>}
          </p>
        )}
        <ol style={{ paddingLeft: 20, display: "flex", flexDirection: "column", gap: 6 }}>
          {ETAPES.map((e) => <li key={e} className="t4">{e}</li>)}
        </ol>
        <div className="rel-actions">
          <button className="btn btn-primary" onClick={() => void copier()}>Copier la macro</button>
          <button className="btn" onClick={() => void enregistrer()}>Enregistrer la macro en fichier</button>
          <button className="btn" disabled={occupe} onClick={() => { setOccupe(true); void synchroniser().finally(() => { setOccupe(false); charger(); }); }}>
            {occupe ? "Synchronisation…" : "Synchroniser maintenant"}
          </button>
        </div>
      </div>
    </section>
  );
}
