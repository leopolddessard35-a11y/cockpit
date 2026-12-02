import { useCallback, useEffect, useState } from "react";
import type { LivraisonAVenir, Pont } from "../pont/contrat";
import { CartePreparation } from "../composants/Recette";
import { Info } from "../composants/Formulaire";
import { InitialisationSuivi } from "../composants/InitialisationSuivi";

/**
 * Vue Livraisons (CDC §5) : les livraisons à venir de tous les projets, du plus proche au plus lointain, avec leur taux de
 * préparation. Une livraison ne passe « prête » que si ses tests sont OK ; à la date, un brouillon de message au client se copie.
 */
export function Livraisons({ pont }: { pont: Pont }) {
  const [liste, setListe] = useState<LivraisonAVenir[] | null>(null);
  const [erreur, setErreur] = useState<string | null>(null);
  const [suiviOuvert, setSuiviOuvert] = useState(false);
  const charger = useCallback(() => {
    pont.livraisons().then((l) => { setListe(l); setErreur(null); }).catch((e: unknown) => setErreur(e instanceof Error ? e.message : "Les livraisons n'ont pas pu être chargées. Réessayer."));
  }, [pont]);
  useEffect(() => {
    charger();
    return pont.abonner(() => charger());
  }, [pont, charger]);

  if (erreur) return <p className="champ-erreur" role="alert">{erreur}</p>;
  if (!liste) return <p className="t4" role="status">Chargement des livraisons…</p>;

  const pretes = liste.filter((l) => l.pretLe).length;
  return (
    <section className="sec" aria-labelledby="h-livraisons-vue">
      <div className="sec-head">
        <h2 className="t2" id="h-livraisons-vue" style={{ display: "flex", alignItems: "center", gap: 8 }}>
          Livraisons à venir
          <Info texte="Une livraison ne passe « prête » que si tous ses tests de recette sont OK. Vous pouvez forcer en indiquant un motif, consigné. Les tests se gèrent dans l'onglet Recette de chaque projet." />
        </h2>
        <span className="t4">{liste.length} livraison{liste.length > 1 ? "s" : ""} · {pretes} prête{pretes > 1 ? "s" : ""}</span>
        <button className="btn" onClick={() => setSuiviOuvert(true)}>Initialiser les devis et PV</button>
      </div>
      {suiviOuvert && <InitialisationSuivi pont={pont} fermer={() => setSuiviOuvert(false)} termine={() => { setSuiviOuvert(false); charger(); }} />}
      {liste.length === 0 ? (
        <div className="card empty">
          <p className="t2">Aucune livraison à venir</p>
          <p className="t4">Une livraison est un jalon dont le libellé contient « livraison » ou « à livrer », ou une MEP. Ajoutez-la dans le planning d'un projet.</p>
        </div>
      ) : (
        <div style={{ display: "flex", flexDirection: "column", gap: 12 }}>
          {liste.map((l) => (
            <CartePreparation key={l.jalonId} pont={pont} apres={charger} projet={l.projet} brouillon={l.brouillon}
              d={{ jalonId: l.jalonId, libelle: l.libelle, date: l.date, jauge: l.jauge, testsPrevus: l.testsPrevus, testsOk: l.testsOk, testsKo: l.testsKo, pretLe: l.pretLe, forcageMotif: l.forcageMotif, obstaclePret: l.obstaclePret }} />
          ))}
        </div>
      )}
    </section>
  );
}
