import type { ProjetResume } from "../pont/contrat";
import { LIBELLE_SANTE } from "../format";
import { Icone, type NomIcone } from "./Icones";
import { PointSante } from "./Sante";
import { Logo } from "./Logo";
import { Info } from "./Formulaire";

export type Ecran = "aujourdhui" | "tableau" | "boite" | "reunion" | "relances" | "livraisons" | "fiche" | "reglages";

interface ElementNav {
  id: Ecran;
  libelle: string;
  icone: NomIcone;
  compte?: number;
}

/** Barre latérale fine : vues, 8 projets avec leur santé, traitement (CDC §10). */
export function BarreLaterale(props: {
  ecran: Ecran;
  aller: (e: Ecran) => void;
  projets: ProjetResume[];
  projetActif: string | null;
  ouvrirProjet: (id: string) => void;
  creerProjet: () => void;
  aClasser: number;
  relances: number;
  piedDePage: string;
}) {
  const haut: ElementNav[] = [
    { id: "aujourdhui", libelle: "Aujourd'hui", icone: "today" },
    { id: "tableau", libelle: "Tableau de bord", icone: "dash" },
  ];
  const bas: ElementNav[] = [
    { id: "boite", libelle: "Boîte d'entrée", icone: "inbox", compte: props.aClasser },
    { id: "reunion", libelle: "Réunion", icone: "meeting" },
    { id: "livraisons", libelle: "Livraisons", icone: "check" },
    { id: "relances", libelle: "Relances", icone: "bell", compte: props.relances },
  ];

  const bouton = (n: ElementNav) => {
    const actif = props.ecran === n.id || (n.id === "tableau" && props.ecran === "fiche");
    return (
      <button key={n.id} className={`nav-item${actif ? " is-on" : ""}`} aria-current={props.ecran === n.id ? "page" : undefined} onClick={() => props.aller(n.id)}>
        <Icone nom={n.icone} />
        <span>{n.libelle}</span>
        {!!n.compte && <span className="nav-count">{n.compte}</span>}
      </button>
    );
  };

  return (
    <aside className="side" aria-label="Navigation principale">
      <div className="brand">
        <Logo />
        <span>Cockpit</span>
      </div>
      <nav style={{ display: "flex", flexDirection: "column", gap: 4 }} aria-label="Vues">{haut.map(bouton)}</nav>
      <div style={{ display: "flex", alignItems: "center", justifyContent: "space-between" }}>
        <p className="side-title" style={{ display: "flex", alignItems: "center", gap: 6 }}>Projets <Info texte="Un projet par client. Ordre conseillé : 1. vos adresses (Réglages, Profil) ; 2. vos clients (Réglages, Clients) ; 3. vos projets (+ Projet) ; 4. vos premiers imports (Boîte d'entrée)." /></p>
        <button className="btn btn-quiet" onClick={props.creerProjet} aria-label="Créer un projet" title="Créer un projet">+ Projet</button>
      </div>
      <nav className="proj-nav" style={{ display: "flex", flexDirection: "column", gap: 2 }} aria-label="Projets">
        {props.projets.map((p) => (
          <button
            key={p.id}
            className={`nav-item proj-item${props.projetActif === p.id ? " is-on" : ""}`}
            onClick={() => props.ouvrirProjet(p.id)}
            aria-label={`${p.nom}, santé ${LIBELLE_SANTE[p.sante.niveau].toLowerCase()}`}
            title={p.sante.infoBulle}
          >
            <PointSante sante={p.sante} />
            <span className="nm">{p.nom}</span>
          </button>
        ))}
      </nav>
      <nav style={{ display: "flex", flexDirection: "column", gap: 4, marginTop: 16 }} aria-label="Traitement">{bas.map(bouton)}</nav>
      <nav style={{ display: "flex", flexDirection: "column", gap: 4, marginTop: 16 }} aria-label="Paramètres">
        {bouton({ id: "reglages", libelle: "Réglages", icone: "gear" })}
      </nav>
      <div className="side-foot t4">{props.piedDePage}</div>
    </aside>
  );
}
