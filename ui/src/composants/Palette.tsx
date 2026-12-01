import { useEffect, useMemo, useRef, useState } from "react";

export interface Commande {
  libelle: string;
  indice: string;
  executer: () => void;
}

/** Normalise pour une recherche sans accents ni casse. */
const normaliser = (s: string) => s.normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase();

/**
 * Palette de commandes (Ctrl+K, CDC §10) : atteindre un projet, lancer une action en tapant quelques lettres.
 * Flèches pour choisir, Entrée pour exécuter, Échap pour fermer ; le focus revient ensuite à son point de départ.
 */
export function Palette({ commandes, fermer, rechercher }: {
  commandes: Commande[];
  fermer: () => void;
  /** Recherche plein texte dans les mails et captures, à partir de 3 caractères. */
  rechercher?: (texte: string) => Promise<Commande[]>;
}) {
  const [saisie, setSaisie] = useState("");
  const [index, setIndex] = useState(0);
  const [trouves, setTrouves] = useState<Commande[]>([]);
  const champ = useRef<HTMLInputElement>(null);

  useEffect(() => {
    const q = saisie.trim();
    if (!rechercher || q.length < 3) {
      setTrouves([]);
      return;
    }
    let actif = true;
    const minuteur = setTimeout(() => {
      rechercher(q).then((r) => actif && setTrouves(r)).catch(() => actif && setTrouves([]));
    }, 200);
    return () => {
      actif = false;
      clearTimeout(minuteur);
    };
  }, [saisie, rechercher]);

  const filtrees = useMemo(() => {
    const q = normaliser(saisie.trim());
    const statiques = q ? commandes.filter((c) => normaliser(`${c.libelle} ${c.indice}`).includes(q)) : commandes;
    return [...statiques, ...trouves];
  }, [commandes, saisie, trouves]);
  const courant = Math.min(index, Math.max(filtrees.length - 1, 0));

  useEffect(() => {
    const precedent = document.activeElement as HTMLElement | null;
    champ.current?.focus();
    return () => precedent?.focus?.();
  }, []);

  const executer = (c: Commande | undefined) => {
    if (!c) return;
    fermer();
    c.executer();
  };

  return (
    <div className="scrim" onClick={fermer}>
      <div className="palette" role="dialog" aria-modal="true" aria-label="Palette de commandes" onClick={(e) => e.stopPropagation()}>
        <input
          ref={champ}
          id="palette-saisie"
          className="pal-in"
          placeholder="Atteindre un projet, créer une tâche, importer"
          aria-label="Rechercher une commande"
          aria-controls="palette-liste"
          aria-activedescendant={filtrees.length ? `palette-${courant}` : undefined}
          value={saisie}
          onChange={(e) => {
            setSaisie(e.target.value);
            setIndex(0);
          }}
          onKeyDown={(e) => {
            if (e.key === "ArrowDown") {
              e.preventDefault();
              setIndex(Math.min(courant + 1, filtrees.length - 1));
            } else if (e.key === "ArrowUp") {
              e.preventDefault();
              setIndex(Math.max(courant - 1, 0));
            } else if (e.key === "Enter") {
              e.preventDefault();
              executer(filtrees[courant]);
            } else if (e.key === "Escape") {
              e.preventDefault();
              fermer();
            } else if (e.key === "Tab") {
              e.preventDefault(); // le focus reste dans la palette
            }
          }}
        />
        <div className="pal-list" id="palette-liste" role="listbox" aria-label="Commandes">
          {filtrees.map((c, i) => (
            <button
              key={c.libelle}
              id={`palette-${i}`}
              role="option"
              aria-selected={i === courant}
              tabIndex={-1}
              className={`pal-it${i === courant ? " cur" : ""}`}
              onClick={() => executer(c)}
            >
              <span>{c.libelle}</span>
              <span className="t4">{c.indice}</span>
            </button>
          ))}
          {filtrees.length === 0 && (
            <p className="t4" style={{ padding: 12 }}>Aucune commande ni aucun mail ne correspond. Essayez un nom de projet ou un mot du mail.</p>
          )}
        </div>
      </div>
    </div>
  );
}
