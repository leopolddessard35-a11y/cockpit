import type { EtatLivraison, JalonFiche, Livraison, SaisieLivraison } from "../pont/contrat";
import { ETATS_LIVRAISON, libellePv } from "../livraisons";
import { Info } from "./Formulaire";
import { jourMois } from "../format";

export interface ActionsLivraison {
  avancer: (jalonId: string, etape: SaisieLivraison["etape"]) => Promise<void>;
  copier: (texte: string) => Promise<void>;
}

/** Boutons de l'étape suivante : ce qu'il reste à faire, et le retour en arrière en cas d'erreur de clic. */
export function BoutonsLivraison({ etat, jalonId, actions }: { etat: EtatLivraison; jalonId: string; actions: ActionsLivraison }) {
  const bouton = (libelle: string, etape: SaisieLivraison["etape"], primaire = false) => (
    <button key={etape} className={`btn${primaire ? " btn-primary" : ""}`} onClick={() => void actions.avancer(jalonId, etape)}>{libelle}</button>
  );
  switch (etat) {
    case "pv-a-emettre": return <>{bouton("PV envoyé au client", "pv-envoye", true)}{bouton("PV déjà signé", "pv-signe")}</>;
    case "pv-attendu": return <>{bouton("PV signé", "pv-signe", true)}{bouton("Annuler l'envoi", "retour")}</>;
    case "facturation": return <>{bouton("Facturation demandée", "facturation-demandee", true)}{bouton("Annuler la signature", "retour")}</>;
    case "terminee": return bouton("Annuler", "retour");
    default: return null;
  }
}

/** Ligne d'état d'une livraison dans la fiche : PV attendu, devis lié, avancement. */
export function EtatPv({ j }: { j: JalonFiche }) {
  if (!j.livrable || !j.typePv) return null;
  const detail = [
    j.pvSigneLe ? `signé le ${jourMois(j.pvSigneLe)}${j.pvNumero ? ` (${j.pvNumero})` : ""}` : j.pvEnvoyeLe ? `envoyé le ${jourMois(j.pvEnvoyeLe)}` : null,
    j.facturationDemandeeLe ? `facturation demandée le ${jourMois(j.facturationDemandeeLe)}` : null,
    j.devisLibelle ? `devis ${j.devisLibelle}` : null,
  ].filter(Boolean).join(" · ");
  return (
    <span className="t4" style={{ gridColumn: "2 / -1" }}>
      {libellePv(j.typePv)} : {ETATS_LIVRAISON[j.etatLivraison] || "—"}{detail ? ` · ${detail}` : ""}
    </span>
  );
}

/**
 * « Livraisons et facturation » : les PV à émettre et, une fois un PV signé, le rappel de prévenir la collègue qui facture,
 * avec le message prêt à copier (jamais envoyé automatiquement).
 */
export function SectionLivraisons({ livraisons, actions, ouvrirFiche }: { livraisons: Livraison[]; actions: ActionsLivraison; ouvrirFiche: (projetId: string) => void }) {
  if (livraisons.length === 0) return null;
  return (
    <section className="sec" aria-labelledby="h-livraisons">
      <div className="sec-head">
        <h2 className="t2" id="h-livraisons" style={{ display: "flex", alignItems: "center", gap: 8 }}>
          Livraisons et facturation
          <Info texte="Chaque livraison appelle un PV (de recette ou de MEP). Une fois le PV signé, dites à la collègue qui facture de lancer la facture, puis cochez « Facturation demandée »." />
        </h2>
        <span className="t4">{livraisons.length} à traiter</span>
      </div>
      <div className="card" style={{ padding: "4px 16px" }}>
        <ul className="list">
          {livraisons.map((l) => (
            <li key={`${l.jalonId}-${l.etat}`} className="row" style={{ display: "flex", flexDirection: "column", alignItems: "stretch", gap: 8, padding: "12px 0" }}>
              <div style={{ display: "flex", justifyContent: "space-between", gap: 12, flexWrap: "wrap" }}>
                <span>
                  <button className="link" style={{ color: "var(--text)", fontWeight: 600 }} onClick={() => ouvrirFiche(l.projetId)}>{l.projet}</button>
                  {" · "}{l.message}
                </span>
                <span className="tag">{l.joursOuvres > 0 ? `depuis ${l.joursOuvres} j ouvré${l.joursOuvres > 1 ? "s" : ""}` : "aujourd'hui"}</span>
              </div>
              {l.devis && <span className="t4">Devis {l.devis}</span>}
              <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
                <BoutonsLivraison etat={l.etat === "facturation" ? "facturation" : "pv-a-emettre"} jalonId={l.jalonId} actions={actions} />
                {l.etat === "facturation" && l.copie && <button className="btn" onClick={() => void actions.copier(l.copie)}>Copier le message</button>}
              </div>
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}
