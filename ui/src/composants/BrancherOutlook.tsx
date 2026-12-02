import { useCallback, useEffect, useState } from "react";
import type { EtatOutlook, Pont } from "../pont/contrat";
import { Info } from "./Formulaire";
import { useNotifier } from "./Notifications";

const ETAPES_GLISSER = [
  "Cliquer sur « Préparer les dossiers » : Cockpit crée un dossier par projet (ACF, FHW…) dans le dossier de dépôt, puis sur « Ouvrir le dépôt ».",
  "Dans Outlook, ouvrir un de vos dossiers clients (par exemple ACF), cliquer dans la liste des mails et faire Ctrl+A pour tout sélectionner.",
  "Glisser la sélection sur le dossier du même nom dans l'Explorateur (Dépôt\\ACF). Les sous-dossiers comptent aussi : Dépôt\\ACF\\AMS, Dépôt\\FHW\\JIRA CLIENT… Créer le sous-dossier à la main s'il n'existe pas.",
  "Cockpit prend les fichiers en 15 secondes (ou tout de suite avec « Synchroniser maintenant ») et déduit le projet du dossier.",
];

const ETAPES_LOT = [
  "Dans Outlook, ouvrir le dossier (ACF), cliquer dans la liste et Ctrl+A (ou sélectionner 100 à 200 mails, pas davantage).",
  "Clic droit sur la sélection, « Transférer », « Transférer en tant que pièce jointe ». S'envoyer le message à soi-même.",
  "Ouvrir le message reçu, « Télécharger tout » : Outlook enregistre un fichier .zip qui contient tous les mails.",
  "Glisser ce .zip dans le dossier du projet (Dépôt\\ACF). Cockpit en sort chaque mail et déduit le projet du dossier.",
];

const ETAPES_MACRO = [
  "Cliquer sur « Copier la macro ».",
  "Dans Outlook classique : Alt+F11 ouvre l'éditeur. À gauche, développer « Microsoft Outlook Objects », double-cliquer sur « ThisOutlookSession ».",
  "Coller la macro, enregistrer (Ctrl+S) et fermer l'éditeur. Relancer Outlook et accepter les macros.",
  "Pour reprendre le mois dernier et le mois en cours déjà reçus : Alt+F8, « CockpitRattraper », Exécuter.",
];

/**
 * Mails depuis Outlook : on glisse les mails d'un dossier Outlook dans le sous-dossier du dépôt qui porte le nom du projet ; Cockpit déduit
 * le projet du dossier, trie, range. Tout reste sur le PC. La macro (Outlook classique seulement) fait la même chose automatiquement.
 */
export function BrancherOutlook({ pont, synchroniser }: { pont: Pont; synchroniser: () => Promise<void> }) {
  const notifier = useNotifier();
  const [etat, setEtat] = useState<EtatOutlook | null>(null);
  const [occupe, setOccupe] = useState(false);
  const charger = useCallback(() => {
    pont.etatOutlook().then(setEtat).catch(() => notifier("L'état du dépôt n'a pas pu être lu. Réessayer."));
  }, [pont, notifier]);
  useEffect(() => {
    charger();
    return pont.abonner((e) => { if (e.type === "depot.importe" || e.type === "boite.modifiee") charger(); });
  }, [pont, charger]);

  const agir = async (fn: () => Promise<string | void>) => {
    try {
      const message = await fn();
      if (message) notifier(message);
    } catch (e) {
      notifier(e instanceof Error ? e.message : "L'action n'a pas abouti. Réessayer.");
    }
  };
  const copierMacro = () => agir(async () => {
    const { texte } = await pont.macroOutlook();
    try {
      await navigator.clipboard.writeText(texte);
      return "Macro copiée : la coller dans ThisOutlookSession (étape 3).";
    } catch {
      return "Le presse-papiers n'est pas accessible. Utiliser « Enregistrer la macro en fichier », puis l'ouvrir et la copier à la main.";
    }
  });

  const dernier = etat?.dernierRecu ? `${etat.dernierRecu.slice(8, 10)}/${etat.dernierRecu.slice(5, 7)} à ${etat.dernierRecu.slice(11, 13)} h ${etat.dernierRecu.slice(14, 16)}` : null;
  return (
    <section className="sec" aria-labelledby="h-outlook">
      <div className="sec-head">
        <h2 className="t2" id="h-outlook" style={{ display: "flex", alignItems: "center", gap: 8 }}>
          Mails depuis Outlook
          <Info texte="Le nouvel Outlook n'a pas de macros ni d'accès pour Cockpit. On glisse donc les mails d'un dossier Outlook dans le sous-dossier du dépôt qui porte le nom du projet : Cockpit s'en sert pour reconnaître le projet, puis trie et range. Tout reste sur votre PC, rien ne passe par Internet." />
        </h2>
        <span className="t4">{etat?.macroDetectee ? "Des mails sont déjà arrivés" : "Aucun mail reçu pour l'instant"}</span>
      </div>

      <div className="card" style={{ padding: 16, display: "flex", flexDirection: "column", gap: 12 }}>
        {etat && (
          <p className="t4" role="status">
            Dossier de dépôt : <span className="mono">{etat.dossier}</span><br />
            {dernier ? <>Dernier lot reçu : {dernier}.</> : <>Aucun lot reçu pour l'instant.</>}
            {etat.enAttente > 0 && <> {etat.enAttente} fichier{etat.enAttente > 1 ? "s" : ""} en attente.</>}
            {etat.illisibles > 0 && <> {etat.illisibles} fichier{etat.illisibles > 1 ? "s" : ""} illisible{etat.illisibles > 1 ? "s" : ""} (dossier « Illisibles »).</>}
          </p>
        )}
        <h3 className="t3">Glisser-déposer depuis Outlook</h3>
        <ol style={{ paddingLeft: 20, display: "flex", flexDirection: "column", gap: 6 }}>
          {ETAPES_GLISSER.map((e) => <li key={e} className="t4">{e}</li>)}
        </ol>
        <p className="t4">
          Le nouvel Outlook ne dépose souvent qu'un seul mail quand on en glisse plusieurs. Pour un lot, passer par un .zip :
        </p>
        <ol style={{ paddingLeft: 20, display: "flex", flexDirection: "column", gap: 6 }}>
          {ETAPES_LOT.map((e) => <li key={e} className="t4">{e}</li>)}
        </ol>
        <p className="t4">
          Si Outlook n'enregistre pas un mail glissé : l'ouvrir, puis « ⋯ », « Enregistrer sous », dans le dossier du projet. Il n'y a pas d'arrivée
          automatique avec le nouvel Outlook : glisser les nouveaux mails du jour prend une minute. Avec Outlook classique, la macro ci-dessous le fait seule.
        </p>
        <div className="rel-actions">
          <button className="btn btn-primary" onClick={() => void agir(async () => (await pont.preparerDepot()).message)}>Préparer les dossiers</button>
          <button className="btn" onClick={() => void agir(async () => { await pont.ouvrirDepot(); })}>Ouvrir le dépôt</button>
          <button className="btn" disabled={occupe} onClick={() => { setOccupe(true); void synchroniser().finally(() => { setOccupe(false); charger(); }); }}>
            {occupe ? "Synchronisation…" : "Synchroniser maintenant"}
          </button>
        </div>

        <details>
          <summary className="t4" style={{ cursor: "pointer" }}>Outlook classique : macro automatique</summary>
          <div style={{ display: "flex", flexDirection: "column", gap: 12, marginTop: 8 }}>
            <ol style={{ paddingLeft: 20, display: "flex", flexDirection: "column", gap: 6 }}>
              {ETAPES_MACRO.map((e) => <li key={e} className="t4">{e}</li>)}
            </ol>
            <div className="rel-actions">
              <button className="btn" onClick={() => void copierMacro()}>Copier la macro</button>
              <button className="btn" onClick={() => void agir(async () => (await pont.enregistrerMacro()).message)}>Enregistrer la macro en fichier</button>
            </div>
          </div>
        </details>
      </div>
    </section>
  );
}
