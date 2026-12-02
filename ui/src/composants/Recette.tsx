import { useState } from "react";
import { ErreurSaisie, type Commande, type Pont, type StatutTest, type TestFiche } from "../pont/contrat";
import { LIBELLE_STATUT_TEST } from "../recette";
import { jourMois } from "../format";
import { Info } from "./Formulaire";
import { useNotifier } from "./Notifications";

export interface DonneesPreparation {
  jalonId: string;
  libelle: string;
  date: string;
  jauge: string;
  testsPrevus: number;
  testsOk: number;
  testsKo: number;
  pretLe: string | null;
  forcageMotif: string | null;
  obstaclePret: string | null;
}

/**
 * Préparation d'une livraison : jauge « tests OK sur tests prévus », verrouillage (prête seulement si tout est OK) et
 * forçage avec motif consigné (CDC §5). Aucun forçage sans motif.
 */
export function CartePreparation(props: { pont: Pont; d: DonneesPreparation; apres: () => void; brouillon?: string; projet?: string }) {
  const { d, pont } = props;
  const notifier = useNotifier();
  const [forcage, setForcage] = useState(false);
  const [motif, setMotif] = useState("");
  const [erreur, setErreur] = useState<string | null>(null);

  const executer = async (commande: Commande, annulable = false) => {
    setErreur(null);
    try {
      const r = await pont.executer(commande);
      notifier(r.message, annulable ? () => void pont.executer({ type: "livraison.prete", saisie: { jalonId: d.jalonId, forcer: false, motif: null, annuler: true } }).then(props.apres) : undefined);
      setForcage(false);
      setMotif("");
      props.apres();
    } catch (e) {
      setErreur(e instanceof ErreurSaisie || e instanceof Error ? e.message : "L'action n'a pas abouti. Réessayer.");
    }
  };
  const declarer = (forcer: boolean) => executer({ type: "livraison.prete", saisie: { jalonId: d.jalonId, forcer, motif: forcer ? motif : null, annuler: false } }, true);
  const pourcent = d.testsPrevus ? Math.round((d.testsOk / d.testsPrevus) * 100) : 0;

  return (
    <div className="card" style={{ padding: 16, display: "flex", flexDirection: "column", gap: 10 }} role="group" aria-label={`Préparation de ${d.libelle}`}>
      <div style={{ display: "flex", justifyContent: "space-between", gap: 12, flexWrap: "wrap" }}>
        <span className="strong">{props.projet ? `${props.projet} · ` : ""}{d.libelle}</span>
        <span className="tag">{jourMois(d.date)}{d.pretLe ? " · prête" : ""}</span>
      </div>
      <div className="gauge" aria-hidden="true"><i style={{ width: `${pourcent}%` }} /></div>
      <p className="t4">
        {d.jauge}{d.testsKo > 0 ? ` · ${d.testsKo} KO` : ""}
        {d.pretLe && !d.forcageMotif ? ` · prête le ${jourMois(d.pretLe)}` : ""}
      </p>
      {d.forcageMotif && <p className="t4">Prête par forçage le {d.pretLe ? jourMois(d.pretLe) : ""}. Motif : {d.forcageMotif}</p>}
      {d.obstaclePret && !d.pretLe && <p className="t4" role="status">{d.obstaclePret}</p>}
      {erreur && <p className="champ-erreur" role="alert">{erreur}</p>}
      {forcage && (
        <div className="lbl">
          <div className="lbl-ligne">
            <label htmlFor={`motif-${d.jalonId}`}>Motif du forçage</label>
            <Info texte="Pourquoi livrer malgré des tests KO ou non joués. Ce motif est consigné avec la livraison et reste visible." />
          </div>
          <input id={`motif-${d.jalonId}`} className="inp" value={motif} onChange={(e) => setMotif(e.target.value)} />
        </div>
      )}
      <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
        {d.pretLe ? (
          <button className="btn" onClick={() => void executer({ type: "livraison.prete", saisie: { jalonId: d.jalonId, forcer: false, motif: null, annuler: true } })}>Retirer « prête »</button>
        ) : d.obstaclePret ? (
          forcage
            ? <><button className="btn btn-primary" onClick={() => void declarer(true)}>Forcer avec ce motif</button><button className="btn" onClick={() => setForcage(false)}>Annuler</button></>
            : <button className="btn" onClick={() => setForcage(true)}>Forcer…</button>
        ) : (
          <button className="btn btn-primary" onClick={() => void declarer(false)}>Déclarer prête</button>
        )}
        {props.brouillon && d.pretLe && d.date <= new Date().toISOString().slice(0, 10) && (
          <button className="btn" onClick={() => void navigator.clipboard?.writeText(props.brouillon!).then(() => notifier("Message copié : le relire, puis l'envoyer vous-même."))}>Copier le message au client</button>
        )}
      </div>
    </div>
  );
}

const TAG_STATUT: Record<StatutTest, string> = { "a-preparer": "", pret: "", "en-cours": "", ok: "ok", ko: "ko", revalidation: "" };

/** Ligne d'un test : statut, livraison, statuts suivants autorisés (le cycle de vie interdit les raccourcis). */
export function LigneTest(props: { t: TestFiche; changer: (id: string, statut: StatutTest) => void; modifier: (id: string) => void }) {
  const { t } = props;
  return (
    <li className="row" style={{ display: "flex", flexDirection: "column", alignItems: "stretch", gap: 6, padding: "10px 0" }}>
      <div style={{ display: "flex", justifyContent: "space-between", gap: 8, flexWrap: "wrap" }}>
        <span><span className="strong">{t.titre}</span>{t.livraison ? <span className="t4"> · {t.livraison}</span> : <span className="t4"> · sans livraison</span>}</span>
        <span className="tag" data-statut={TAG_STATUT[t.statut]}>{LIBELLE_STATUT_TEST[t.statut]}</span>
      </div>
      {(t.resultatObtenu || t.exigence || t.versionTestee) && (
        <span className="t4">{[t.exigence && `Exigence : ${t.exigence}`, t.versionTestee && `version ${t.versionTestee}`, t.resultatObtenu && `Obtenu : ${t.resultatObtenu}`].filter(Boolean).join(" · ")}</span>
      )}
      <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
        {t.suivants.map((s) => (
          <button key={s} className="btn" onClick={() => props.changer(t.id, s)} aria-label={`${t.titre} : passer à ${LIBELLE_STATUT_TEST[s]}`}>{LIBELLE_STATUT_TEST[s]}</button>
        ))}
        <button className="btn btn-quiet" onClick={() => props.modifier(t.id)} aria-label={`Modifier ${t.titre}`}>Modifier</button>
      </div>
    </li>
  );
}
