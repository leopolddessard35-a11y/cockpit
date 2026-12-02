import { useEffect, useMemo, useState } from "react";
import type { ApercuArchive, DateIso, Pont } from "../pont/contrat";
import { Info } from "./Formulaire";
import { Icone } from "./Icones";

const jourIso = (d: Date) => d.toISOString().slice(0, 10);

/** Volume à partir duquel on prévient : chaque mail importé reste à valider dans la boîte d'entrée. */
const SEUIL_ALERTE = 1000;

/**
 * Import d'une archive Outlook (.pst, .ost) : choisir le fichier (sélecteur de Windows, lecture locale), cocher les dossiers
 * à importer, fixer la date de départ, puis suivre l'avancement. Un seul import, annulable en bloc pendant 30 jours.
 */
export function ImportArchive(props: {
  pont: Pont;
  aujourdhui: DateIso;
  fermer: () => void;
  termine: (message: string, erreurs: string[]) => void;
}) {
  const { pont } = props;
  const [archive, setArchive] = useState<{ chemin: string; apercu: ApercuArchive } | null>(null);
  const [cochees, setCochees] = useState<Set<string>>(new Set());
  const [depuis, setDepuis] = useState(() => {
    const d = new Date(`${props.aujourdhui}T12:00:00Z`);
    d.setUTCMonth(d.getUTCMonth() - 3);
    return jourIso(d);
  });
  const [rangerAuto, setRangerAuto] = useState(true);
  const [ignorerSansProjet, setIgnorerSansProjet] = useState(false);
  const [etat, setEtat] = useState<"attente" | "lecture" | "import">("attente");
  const [erreur, setErreur] = useState<string | null>(null);
  const [progres, setProgres] = useState<{ fait: number; total: number } | null>(null);

  useEffect(() => {
    const echap = (e: KeyboardEvent) => e.key === "Escape" && etat !== "import" && props.fermer();
    window.addEventListener("keydown", echap);
    const desabonner = pont.abonner((e) => { if (e.type === "import.progression") setProgres({ fait: e.fait, total: e.total }); });
    return () => { window.removeEventListener("keydown", echap); desabonner(); };
  }, [pont, props, etat]);

  const choisir = async () => {
    setErreur(null);
    setEtat("lecture");
    try {
      const choix = await pont.choisirArchive();
      if (!choix) return;
      const apercu = await pont.analyserArchive(choix.chemin);
      setArchive({ chemin: choix.chemin, apercu });
      setCochees(new Set());
    } catch (e) {
      setErreur(e instanceof Error ? e.message : "L'archive n'a pas pu être lue. Réessayer.");
    } finally {
      setEtat("attente");
    }
  };

  const total = useMemo(
    () => archive?.apercu.dossiers.filter((d) => cochees.has(d.chemin)).reduce((n, d) => n + d.messages, 0) ?? 0,
    [archive, cochees],
  );

  const importer = async () => {
    if (!archive) return;
    setErreur(null);
    setProgres({ fait: 0, total });
    setEtat("import");
    try {
      const resultat = await pont.importerArchive(archive.chemin, [...cochees], depuis || null, total, { rangerAuto, ignorerSansProjet });
      props.termine(resultat.message, resultat.erreurs);
    } catch (e) {
      setErreur(e instanceof Error ? e.message : "L'import n'a pas abouti. Les messages déjà importés restent annulables dans Réglages, Imports.");
      setEtat("attente");
    }
  };

  const basculer = (chemin: string, coche: boolean) =>
    setCochees((avant) => { const s = new Set(avant); if (coche) s.add(chemin); else s.delete(chemin); return s; });

  const occupe = etat !== "attente";
  return (
    <aside className="panel" aria-label="Importer une archive Outlook">
      <div className="rel-head">
        <div>
          <h2 className="t2">Importer une archive Outlook</h2>
          <p className="t4">Fichier .pst ou .ost, lu sur ce PC : rien n'est envoyé sur Internet et l'archive n'est pas modifiée.</p>
        </div>
        <button className="btn btn-icon btn-quiet" onClick={props.fermer} disabled={etat === "import"} aria-label="Fermer le panneau"><Icone nom="close" /></button>
      </div>

      <div className="formulaire">
        <div>
          <button className={`btn${archive ? "" : " btn-primary"}`} onClick={() => void choisir()} disabled={occupe}>
            {archive ? "Choisir une autre archive" : "Choisir une archive"}
          </button>
          <span style={{ marginLeft: 8 }}><Info texte="Dans Outlook classique : Fichier, Ouvrir et exporter, Importer/Exporter, Exporter vers un fichier, Fichier de données Outlook (.pst). Le nouvel Outlook n'exporte pas de .pst." /></span>
          {etat === "lecture" && <p className="t4" role="status">Lecture de l'archive…</p>}
        </div>

        {erreur && <p className="champ-erreur" role="alert">{erreur}</p>}

        {archive && (
          <>
            <p className="t4">
              <b>{archive.apercu.nomFichier}</b> · {Math.round(archive.apercu.taille / 1_000_000)} Mo · {archive.apercu.totalMessages} messages
            </p>
            <fieldset style={{ border: 0, padding: 0, margin: 0 }}>
              <legend className="t4" style={{ marginBottom: 8, display: "flex", alignItems: "center", gap: 6 }}>
                Dossiers à importer
                <Info texte="Cochez les dossiers d'un même client : les mails sont reconnus par leur domaine ou leurs mots-clés. Évitez les dossiers supprimés, indésirables ou brouillons." />
              </legend>
              <ul className="liste-dossiers" style={{ display: "flex", flexDirection: "column", gap: 4 }}>
                {archive.apercu.dossiers.map((d, i) => (
                  <li key={d.chemin} style={{ paddingLeft: d.profondeur * 20 }}>
                    <label className="chk" htmlFor={`dossier-${i}`}>
                      <input id={`dossier-${i}`} type="checkbox" checked={cochees.has(d.chemin)} disabled={occupe}
                        onChange={(e) => basculer(d.chemin, e.target.checked)} />
                      <span>{d.nom} <span className="t4">· {d.messages} {d.messages > 1 ? "messages" : "message"}</span></span>
                    </label>
                  </li>
                ))}
              </ul>
            </fieldset>

            <div className="lbl">
              <div className="lbl-ligne">
                <label htmlFor="archive-depuis">Messages reçus ou envoyés depuis le</label>
                <Info texte="Trois mois par défaut. Videz la date pour tout importer. Les messages plus anciens sont ignorés." />
              </div>
              <input id="archive-depuis" className="inp" type="date" value={depuis} max={props.aujourdhui} onChange={(e) => setDepuis(e.target.value)} disabled={occupe} />
            </div>

            <fieldset style={{ border: 0, padding: 0, margin: 0 }}>
              <legend className="t4" style={{ marginBottom: 8, display: "flex", alignItems: "center", gap: 6 }}>
                Classement par l'objet
                <Info texte="Si l'objet d'un mail contient le nom d'un projet entre crochets, par exemple « [ACF] Point du lundi », le projet est reconnu sans ambiguïté. Le nom du projet, de son client ou d'un module (AMS, PIFI) est accepté, ainsi que les mots-clés d'import du projet." />
              </legend>
              <div style={{ display: "flex", flexDirection: "column", gap: 8 }}>
                <label className="chk" htmlFor="archive-ranger">
                  <input id="archive-ranger" type="checkbox" checked={rangerAuto} disabled={occupe} onChange={(e) => setRangerAuto(e.target.checked)} />
                  <span>Ranger tout de suite les mails dont le projet est entre crochets<span className="t4"> · les mails du mois et du mois dernier créent leurs tâches, les archives sont rangées sans action</span></span>
                </label>
                <label className="chk" htmlFor="archive-ignorer">
                  <input id="archive-ignorer" type="checkbox" checked={ignorerSansProjet} disabled={occupe} onChange={(e) => setIgnorerSansProjet(e.target.checked)} />
                  <span>Ne pas importer les mails sans projet entre crochets<span className="t4"> · ils pourront être importés plus tard</span></span>
                </label>
              </div>
            </fieldset>

            {total > SEUIL_ALERTE && !ignorerSansProjet && (
              <p className="avertissement" role="status">
                Jusqu'à {total} messages dont {rangerAuto ? "ceux sans projet entre crochets resteront" : "tous resteront"} à valider un par un dans la boîte d'entrée. Importer client par client, raccourcir la période ou cocher « Ne pas importer les mails sans projet entre crochets » évite de s'y noyer. L'import reste annulable en bloc.
              </p>
            )}

            {etat === "import" && progres && (
              <div role="status" aria-live="polite">
                <div className="gauge" aria-hidden="true"><i style={{ width: `${progres.total ? Math.min(100, Math.round((progres.fait / progres.total) * 100)) : 5}%` }} /></div>
                <p className="t4">Import en cours : {progres.fait} messages traités{progres.total ? ` sur ${progres.total} au plus` : ""}…</p>
              </div>
            )}

            <div className="rel-actions">
              <button className="btn btn-primary" onClick={() => void importer()} disabled={occupe || cochees.size === 0}>
                {etat === "import" ? "Import en cours…" : `Importer ${total > 0 ? `jusqu'à ${total} messages` : "les dossiers cochés"}`}
              </button>
              <button className="btn" onClick={props.fermer} disabled={etat === "import"}>Annuler</button>
            </div>
          </>
        )}
      </div>
    </aside>
  );
}
