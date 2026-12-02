import { useEffect, useState } from "react";
import type { ApercuSuivi, DateIso, Pont } from "../pont/contrat";
import { lireFichiers } from "../fichiers";
import { Info } from "./Formulaire";
import { Icone } from "./Icones";
import { useNotifier } from "./Notifications";

/** Août 2024 : on ne remonte pas avant (demande de l'utilisateur). */
const DEPUIS_PAR_DEFAUT: DateIso = "2024-08-01";

/**
 * Initialisation des devis et des PV depuis le fichier de suivi partagé (.xlsx) : choisir le fichier, voir ce qui sera repris
 * (projets à créer compris), puis confirmer. Lecture locale ; le fichier n'est jamais modifié ; tout s'annule d'un geste.
 */
export function InitialisationSuivi(props: { pont: Pont; fermer: () => void; termine: () => void }) {
  const { pont } = props;
  const notifier = useNotifier();
  const [fichier, setFichier] = useState<{ nom: string; contenu: string } | null>(null);
  const [depuis, setDepuis] = useState<DateIso>(DEPUIS_PAR_DEFAUT);
  const [apercu, setApercu] = useState<ApercuSuivi | null>(null);
  const [occupe, setOccupe] = useState(false);
  const [erreur, setErreur] = useState<string | null>(null);

  useEffect(() => {
    const echap = (e: KeyboardEvent) => e.key === "Escape" && !occupe && props.fermer();
    window.addEventListener("keydown", echap);
    return () => window.removeEventListener("keydown", echap);
  }, [props, occupe]);

  const analyser = async (nom: string, contenu: string, date: DateIso) => {
    setErreur(null);
    setOccupe(true);
    try {
      setApercu(await pont.analyserSuivi(nom, contenu, date));
    } catch (e) {
      setApercu(null);
      setErreur(e instanceof Error ? e.message : "Le fichier n'a pas pu être analysé. Réessayer.");
    } finally {
      setOccupe(false);
    }
  };

  const choisir = async (liste: FileList | null) => {
    const f = liste?.[0];
    if (!f) return;
    setErreur(null);
    try {
      const [lu] = await lireFichiers([f]);
      const choisi = { nom: f.name, contenu: lu!.contenuBase64 };
      setFichier(choisi);
      await analyser(choisi.nom, choisi.contenu, depuis);
    } catch (e) {
      setErreur(e instanceof Error ? e.message : "Le fichier n'a pas pu être lu. Réessayer.");
    }
  };

  const changerDate = (date: DateIso) => {
    setDepuis(date);
    if (fichier && date) void analyser(fichier.nom, fichier.contenu, date);
  };

  const initialiser = async () => {
    setErreur(null);
    setOccupe(true);
    try {
      const r = await pont.initialiserSuivi(depuis);
      notifier(r.message, () => void pont.annulerInitialisationSuivi().then((a) => notifier(a.message)));
      props.termine();
    } catch (e) {
      setErreur(e instanceof Error ? e.message : "L'initialisation n'a pas abouti. Rien n'a été créé à moitié : réessayer.");
      setOccupe(false);
    }
  };

  const rien = apercu !== null && apercu.devis === 0 && apercu.pv === 0;
  const acreer = apercu?.projets.filter((p) => p.aCreer).map((p) => p.projet) ?? [];
  return (
    <aside className="panel" aria-label="Initialiser depuis le fichier de suivi">
      <div className="rel-head">
        <div>
          <h2 className="t2">Initialiser les devis et les PV</h2>
          <p className="t4">Depuis le fichier de suivi partagé (.xlsx), lu sur ce PC : il n'est ni envoyé ni modifié.</p>
        </div>
        <button className="btn btn-icon btn-quiet" onClick={props.fermer} disabled={occupe} aria-label="Fermer le panneau"><Icone nom="close" /></button>
      </div>

      <div className="formulaire">
        <div className="lbl">
          <div className="lbl-ligne">
            <label htmlFor="suivi-fichier">Fichier de suivi</label>
            <Info texte="Le classeur « Suivi des prospects, clients, devis, propal, licences, PV » : il doit contenir les feuilles « devis et propositions » et « PV - Chronos ». Seuls vos clients (ACF, GARDP, IECD, FHW, Windler, Agronutrition, RSF, FAGI) sont repris." />
          </div>
          <input id="suivi-fichier" className="inp" type="file" accept=".xlsx" disabled={occupe} onChange={(e) => { void choisir(e.target.files); e.target.value = ""; }} />
          {fichier && <p className="t4">{fichier.nom}</p>}
        </div>

        <div className="lbl">
          <div className="lbl-ligne">
            <label htmlFor="suivi-depuis">Reprendre à partir du</label>
            <Info texte="Les devis du fichier n'ont pas de date : leur numéro et leurs factures servent à situer ceux d'avant cette date, qui sont laissés de côté. Les PV sont filtrés sur leur date de livraison." />
          </div>
          <input id="suivi-depuis" className="inp" type="date" value={depuis} onChange={(e) => changerDate(e.target.value)} disabled={occupe} />
        </div>

        {occupe && !apercu && <p className="t4" role="status">Lecture du fichier…</p>}
        {erreur && <p className="champ-erreur" role="alert">{erreur}</p>}

        {apercu && (
          <div role="status" aria-live="polite" style={{ display: "flex", flexDirection: "column", gap: 12 }}>
            <p className="strong">{apercu.message}</p>
            {apercu.projets.length > 0 && (
              <table className="table-suivi">
                <caption className="t4" style={{ textAlign: "left" }}>Ce qui sera repris, projet par projet</caption>
                <thead><tr><th scope="col">Projet</th><th scope="col">Devis</th><th scope="col">dont signés</th><th scope="col">PV</th></tr></thead>
                <tbody>
                  {apercu.projets.map((p) => (
                    <tr key={p.projet}>
                      <th scope="row">{p.projet}{p.aCreer && <span className="t4"> · à créer</span>}</th>
                      <td>{p.devis}</td><td>{p.devisSignes}</td><td>{p.pv}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
            {acreer.length > 0 && (
              <p className="t4">
                Projets créés avec leur client, sans mode précisé (à régler dans la fiche) : {acreer.join(", ")}.
              </p>
            )}
            <p className="t4">
              Laissés de côté : {apercu.avantLaDate} avant le {depuis.split("-").reverse().join("/")}, {apercu.dejaPresents} déjà dans Cockpit,
              {" "}{apercu.annules} annulés ou perdus, {apercu.autresClients} lignes d'autres clients.
            </p>
          </div>
        )}

        <div className="rel-actions">
          <button className="btn btn-primary" onClick={() => void initialiser()} disabled={occupe || !apercu || rien}>
            {occupe && apercu ? "Initialisation…" : "Initialiser"}
          </button>
          <button className="btn" onClick={props.fermer} disabled={occupe}>Annuler</button>
        </div>
      </div>
    </aside>
  );
}
