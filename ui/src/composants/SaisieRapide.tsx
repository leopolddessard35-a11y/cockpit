import { useEffect, useRef, useState } from "react";
import type { Pont } from "../pont/contrat";
import { useNotifier } from "./Notifications";

/**
 * Saisie rapide (Ctrl+Alt+N, même depuis une autre application) : une tâche notée en deux secondes, sans projet ;
 * elle apparaît dans Aujourd'hui et se rattache à un projet plus tard.
 */
export function SaisieRapide({ pont, fermer }: { pont: Pont; fermer: () => void }) {
  const notifier = useNotifier();
  const [titre, setTitre] = useState("");
  const [erreur, setErreur] = useState<string | null>(null);
  const champ = useRef<HTMLInputElement>(null);
  useEffect(() => champ.current?.focus(), []);

  const enregistrer = async () => {
    if (!titre.trim()) {
      setErreur("Écrire la tâche à retenir, par exemple « Rappeler le client ».");
      return;
    }
    try {
      const r = await pont.executer({
        type: "tache.enregistrer",
        saisie: { id: null, projetId: null, titre: titre.trim(), echeance: null, priorite: "normale", faite: false, confirmerJourNonOuvre: true, module: null },
      });
      notifier(r.message);
      fermer();
    } catch (e) {
      setErreur(e instanceof Error ? e.message : "La tâche n'a pas été enregistrée. Réessayer.");
    }
  };

  return (
    <div className="scrim" role="presentation" onMouseDown={(e) => e.target === e.currentTarget && fermer()}>
      <div className="palette" style={{ padding: 16, display: "flex", flexDirection: "column", gap: 8 }} role="dialog" aria-modal="true" aria-label="Saisie rapide d'une tâche">
        <label className="t4" htmlFor="saisie-rapide-globale">Nouvelle tâche, sans projet</label>
        <input
          id="saisie-rapide-globale"
          ref={champ}
          className="inp"
          value={titre}
          placeholder="Par exemple : Rappeler le client avant jeudi"
          aria-invalid={erreur ? true : undefined}
          onChange={(e) => { setTitre(e.target.value); setErreur(null); }}
          onKeyDown={(e) => {
            if (e.key === "Enter") { e.preventDefault(); void enregistrer(); }
            if (e.key === "Escape") fermer();
          }}
        />
        {erreur && <p className="champ-erreur" role="alert">{erreur}</p>}
        <p className="t4"><kbd>Entrée</kbd> enregistre · <kbd>Échap</kbd> ferme</p>
      </div>
    </div>
  );
}
