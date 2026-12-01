import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from "react";

/** Message bref en bas d'écran, avec « Annuler » quand l'action est réversible (CDC §10). */
interface Notification {
  texte: string;
  annuler?: () => void;
}

const Contexte = createContext<(texte: string, annuler?: () => void) => void>(() => {});

export const useNotifier = () => useContext(Contexte);

export function FournisseurNotifications({ children, dureeMs = 6000 }: { children: ReactNode; dureeMs?: number }) {
  const [courante, setCourante] = useState<Notification | null>(null);
  const minuteur = useRef<ReturnType<typeof setTimeout>>();

  const notifier = useCallback(
    (texte: string, annuler?: () => void) => {
      clearTimeout(minuteur.current);
      setCourante({ texte, annuler });
      minuteur.current = setTimeout(() => setCourante(null), dureeMs);
    },
    [dureeMs],
  );

  useEffect(() => () => clearTimeout(minuteur.current), []);

  return (
    <Contexte.Provider value={notifier}>
      {children}
      <div aria-live="polite">
        {courante && (
          <div className="toast" role="status">
            <span>{courante.texte}</span>
            {courante.annuler && (
              <button
                className="btn"
                onClick={() => {
                  const annuler = courante.annuler;
                  setCourante(null);
                  annuler?.();
                }}
              >
                Annuler
              </button>
            )}
          </div>
        )}
      </div>
    </Contexte.Provider>
  );
}
