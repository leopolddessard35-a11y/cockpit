import type { Instantane } from "../pont/contrat";
import { CarteRelance } from "../composants/CarteRelance";
import { Icone } from "../composants/Icones";

export interface ActionsRelance {
  copier: (texte: string) => Promise<boolean>;
  ouvrirOutlook: () => void;
  reporter: (id: string, jours: 1 | 3 | 7) => void;
  recue: (id: string) => void;
  importer: () => void;
}

/** File « Relances du jour » : 5 cartes au maximum, triées par score (CDC §7). */
export function SectionRelances({ donnees, filtreProjet, detail, actions }: {
  donnees: Instantane;
  filtreProjet: string | null;
  detail: boolean;
  actions: ActionsRelance;
}) {
  const relances = donnees.relances.filter((r) => !filtreProjet || r.projetId === filtreProjet);
  const projet = (id: string) => donnees.projets.find((p) => p.id === id)!;
  return (
    <section className="sec" aria-labelledby="h-rel" style={{ minWidth: 0 }}>
      <div className="sec-head">
        <h2 className="t2" id="h-rel">Relances du jour</h2>
        <span className="t4">{relances.length} sur 5 maximum</span>
      </div>
      <p className="t4" style={{ marginTop: -8 }}>
        Dernier import : {donnees.dernierImport}. Importez avant de relancer, pour ne pas relancer un client qui a déjà répondu.
      </p>
      {relances.length === 0 && (
        <div className="card empty">
          <p className="t2">Rien à relancer aujourd'hui</p>
          <p className="t4">Les prochaines relances apparaîtront ici dès qu'un délai client sera dépassé.</p>
          <button className="btn btn-primary" onClick={actions.importer}>
            <Icone nom="upload" />
            Importer
          </button>
        </div>
      )}
      {relances.map((r) => (
        <CarteRelance
          key={r.id}
          relance={r}
          projet={projet(r.projetId)}
          detail={detail}
          copier={actions.copier}
          ouvrirOutlook={actions.ouvrirOutlook}
          reporter={(j) => actions.reporter(r.id, j)}
          recue={() => actions.recue(r.id)}
        />
      ))}
    </section>
  );
}
