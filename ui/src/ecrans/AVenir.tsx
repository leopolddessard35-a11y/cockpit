import { Icone } from "../composants/Icones";

/** Écran pas encore construit : dit ce qui arrive et dans quelle phase, sans faux contenu. */
export function AVenir({ titre, phase, contenu, retour }: { titre: string; phase: string; contenu: string[]; retour: () => void }) {
  return (
    <section className="card a-venir" aria-labelledby="h-avenir" style={{ padding: 24 }}>
      <h2 className="t2" id="h-avenir">{titre} : prévu en {phase}</h2>
      <p className="t4">Cet écran figure dans les maquettes validées. Il sera construit dans la phase indiquée, avec :</p>
      <ul className="bul">{contenu.map((c) => <li key={c}>{c}</li>)}</ul>
      <button className="btn" onClick={retour} style={{ marginTop: 8 }}>
        <Icone nom="back" />
        Revenir à Aujourd'hui
      </button>
    </section>
  );
}
