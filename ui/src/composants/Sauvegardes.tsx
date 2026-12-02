import { useCallback, useEffect, useState } from "react";
import type { ListeSauvegardes, Pont } from "../pont/contrat";
import { Info } from "./Formulaire";
import { useNotifier } from "./Notifications";

/**
 * Sauvegardes chiffrées (une par jour, 30 jours) et restauration guidée (CDC §9). La base ne peut pas être remplacée pendant
 * qu'elle est ouverte : la restauration est programmée, puis faite à la prochaine ouverture ; l'ancienne base est conservée.
 */
export function Sauvegardes({ pont }: { pont: Pont }) {
  const notifier = useNotifier();
  const [liste, setListe] = useState<ListeSauvegardes | null>(null);
  const [choix, setChoix] = useState<string | null>(null);
  const charger = useCallback(() => {
    pont.sauvegardes().then(setListe).catch(() => notifier("La liste des sauvegardes n'a pas pu être chargée. Réessayer."));
  }, [pont, notifier]);
  useEffect(charger, [charger]);

  if (!liste) return null;

  const programmer = async (nom: string) => {
    try {
      const r = await pont.restaurerSauvegarde(nom);
      setChoix(null);
      notifier(r.message);
      charger();
    } catch (e) {
      notifier(e instanceof Error ? e.message : "La restauration n'a pas pu être programmée. Réessayer.");
    }
  };

  return (
    <section className="sec" aria-labelledby="h-sauvegardes">
      <div className="sec-head">
        <h2 className="t2" id="h-sauvegardes" style={{ display: "flex", alignItems: "center", gap: 8 }}>
          Sauvegardes chiffrées
          <Info texte="Une sauvegarde chiffrée est faite chaque jour à l'ouverture et conservée 30 jours, dans le dossier de données de Cockpit. Elle contient la base et les originaux importés." />
        </h2>
        <span className="t4">{liste.sauvegardes.length} sauvegarde{liste.sauvegardes.length > 1 ? "s" : ""}</span>
      </div>

      {liste.restaurationProgrammee && (
        <div className="banner" role="status">
          <span className="t4">Une restauration est programmée : <b>fermer Cockpit puis le rouvrir</b> pour l'appliquer. Votre base actuelle sera conservée à côté.</span>
          <button className="btn" onClick={() => void pont.annulerRestauration().then(charger)}>Annuler la restauration</button>
        </div>
      )}

      {liste.sauvegardes.length === 0 ? (
        <div className="card empty">
          <p className="t2">Aucune sauvegarde pour l'instant</p>
          <p className="t4">La première est faite à l'ouverture de Cockpit, une fois par jour.</p>
        </div>
      ) : (
        <div className="card" style={{ padding: "4px 16px" }}>
          <ul className="list">
            {liste.sauvegardes.map((s) => (
              <li key={s.nom} className="row">
                <span><span className="strong">{s.libelle}</span><br /><span className="t4">{s.tailleMo} Mo · chiffrée</span></span>
                {choix === s.nom ? (
                  <span style={{ display: "flex", gap: 8, alignItems: "center" }}>
                    <span className="t4">Remplacer vos données par celles-ci au prochain démarrage ?</span>
                    <button className="btn btn-primary" onClick={() => void programmer(s.nom)}>Confirmer la restauration</button>
                    <button className="btn" onClick={() => setChoix(null)}>Annuler</button>
                  </span>
                ) : (
                  <button className="btn" onClick={() => setChoix(s.nom)}>Restaurer…</button>
                )}
              </li>
            ))}
          </ul>
        </div>
      )}
    </section>
  );
}
