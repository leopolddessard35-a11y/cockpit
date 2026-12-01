import type { DateIso, Evenement, Instantane, Pont, ResultatTraitement } from "../pont/contrat";
import { ACTIONS, AUJOURDHUI, BOITE, DEBUT_FRISE, ECHEANCES, FERIES, JALONS, JOURS_OUVRES_A_VENIR, PROJETS, RELANCES } from "./donnees";

/**
 * Pont de démonstration : sert le jeu de données des maquettes, en mémoire, pour l'aperçu
 * dans un navigateur et pour les tests de l'interface. Aucune donnée n'est enregistrée.
 */

// Réplique minimale du calendrier, uniquement pour dater un report dans l'aperçu.
// L'application utilise Cockpit.Domain.Calendrier.
const FERIES_DEMO = new Set(["2026-12-25", "2027-01-01"]);
function ajouterJoursOuvres(depart: DateIso, n: number): DateIso {
  const d = new Date(`${depart}T12:00:00Z`);
  while (n > 0) {
    d.setUTCDate(d.getUTCDate() + 1);
    const iso = d.toISOString().slice(0, 10);
    if (d.getUTCDay() % 6 !== 0 && !FERIES_DEMO.has(iso)) n--;
  }
  return d.toISOString().slice(0, 10);
}

export function creerPontDemo(options: { delaiMs?: number } = {}): Pont {
  const faites = new Set<string>();
  const masquees = new Set<string>();
  const ecouteurs = new Set<(e: Evenement) => void>();
  const traites: string[] = [];
  const nomProjet = (id: string) => PROJETS.find((p) => p.id === id)?.nom ?? "ce projet";
  const accord = (n: number) => `${n} action${n > 1 ? "s" : ""} ajoutée${n > 1 ? "s" : ""}`;
  const apercu = "Aperçu : les fichiers ne sont pas analysés ici. Dans l'application, ils sont lus sur votre poste, sans envoi sur Internet.";
  const attendre = <T>(valeur: T) =>
    new Promise<T>((r) => (options.delaiMs ? setTimeout(() => r(valeur), options.delaiMs) : r(valeur)));
  const emettre = (e: Evenement) => ecouteurs.forEach((f) => f(e));

  return {
    source: "demonstration",
    instantane(): Promise<Instantane> {
      return attendre({
        aujourdhui: AUJOURDHUI,
        dernierImport: "hier 17 h",
        projets: PROJETS,
        actions: ACTIONS.map((a) => ({ ...a, faite: faites.has(a.id) })),
        echeances: ECHEANCES,
        jalons: JALONS,
        relances: RELANCES.filter((r) => !masquees.has(r.id)).slice(0, 5),
        joursOuvresAVenir: JOURS_OUVRES_A_VENIR,
        feries: FERIES,
        debutFrise: DEBUT_FRISE,
      });
    },
    async marquerAction(id, faite) {
      if (faite) faites.add(id);
      else faites.delete(id);
      emettre({ type: "actions.modifiees" });
    },
    async reporterRelance(id, joursOuvres) {
      masquees.add(id);
      emettre({ type: "relances.modifiees" });
      return { reprise: ajouterJoursOuvres(AUJOURDHUI, joursOuvres) };
    },
    async marquerRelanceRecue(id) {
      masquees.add(id);
      emettre({ type: "relances.modifiees" });
    },
    async annulerRelance(id) {
      masquees.delete(id);
      emettre({ type: "relances.modifiees" });
    },
    async boite() {
      const projets = PROJETS.map((p) => ({ id: p.id, nom: p.nom })).sort((a, b) => a.nom.localeCompare(b.nom, "fr"));
      return attendre({ elements: BOITE.filter((b) => !traites.includes(b.element.id)).map((b) => b.element), projets });
    },
    async importerFichiers(fichiers) {
      return { message: `${fichiers.length} fichier${fichiers.length > 1 ? "s" : ""} reçu${fichiers.length > 1 ? "s" : ""}. ${apercu}`, erreurs: [] };
    },
    async importerTexte() {
      return { message: `Texte reçu. ${apercu}`, erreurs: [] };
    },
    async validerElement(id, projetId): Promise<ResultatTraitement> {
      const b = BOITE.find((x) => x.element.id === id)!;
      traites.push(id);
      emettre({ type: "boite.modifiee" });
      const corrige = b.element.projetPropose !== projetId && b.adresse;
      return {
        message: `Classé dans ${nomProjet(projetId)} · ${accord(b.element.actions.length)}.`,
        regleCreee: corrige ? `Règle créée : ${b.adresse} sera proposé pour « ${nomProjet(projetId)} ». Vous pourrez la modifier.` : null,
      };
    },
    async ignorerElement(id) {
      traites.push(id);
      emettre({ type: "boite.modifiee" });
      return { message: "Élément ignoré. Il reste dans l'historique d'import pendant 30 jours.", regleCreee: null };
    },
    async annulerDernierClassement() {
      if (!traites.pop()) return null;
      emettre({ type: "boite.modifiee" });
      return { message: "Classement annulé : l'élément est de retour dans la boîte d'entrée.", regleCreee: null };
    },
    abonner(ecouteur) {
      ecouteurs.add(ecouteur);
      return () => ecouteurs.delete(ecouteur);
    },
  };
}
