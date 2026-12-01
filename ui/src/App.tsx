import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { Instantane, Pont } from "./pont/contrat";
import { jourLong, jourMois } from "./format";
import { useTheme } from "./theme";
import { BarreLaterale, type Ecran } from "./composants/BarreLaterale";
import { Icone, SpriteIcones } from "./composants/Icones";
import { useNotifier } from "./composants/Notifications";
import { Palette, type Commande } from "./composants/Palette";
import { PanneauProjet } from "./composants/PanneauProjet";
import { Aujourdhui } from "./ecrans/Aujourdhui";
import { AVenir } from "./ecrans/AVenir";
import { SectionRelances, type ActionsRelance } from "./ecrans/SectionRelances";
import { TableauDeBord } from "./ecrans/TableauDeBord";

/** Chargement de l'instantané, rafraîchi à chaque événement du bus (CDC §8). */
function useInstantane(pont: Pont) {
  const [donnees, setDonnees] = useState<Instantane | null>(null);
  const [erreur, setErreur] = useState(false);
  const [lent, setLent] = useState(false);

  const charger = useCallback(() => {
    setErreur(false);
    // Squelette seulement si l'attente dépasse 200 ms : pas de clignotement.
    const minuteur = setTimeout(() => setLent(true), 200);
    pont
      .instantane()
      .then(setDonnees)
      .catch(() => setErreur(true))
      .finally(() => {
        clearTimeout(minuteur);
        setLent(false);
      });
  }, [pont]);

  useEffect(() => {
    charger();
    return pont.abonner(() => charger());
  }, [pont, charger]);

  return { donnees, erreur, lent, recharger: charger };
}

export function App({ pont }: { pont: Pont }) {
  const { donnees, erreur, lent, recharger } = useInstantane(pont);
  const theme = useTheme();
  const notifier = useNotifier();
  const [ecran, setEcran] = useState<Ecran>("aujourdhui");
  const [ficheId, setFicheId] = useState<string | null>(null);
  const [panneau, setPanneau] = useState<string | null>(null);
  const [palette, setPalette] = useState(false);
  const [filtre, setFiltre] = useState<string | null>(null);
  const contenu = useRef<HTMLElement>(null);

  const aller = useCallback((e: Ecran) => {
    setEcran(e);
    setPanneau(null);
    contenu.current?.scrollTo?.({ top: 0 });
  }, []);
  const ouvrirFiche = useCallback((id: string) => {
    setFicheId(id);
    aller("fiche");
  }, [aller]);

  // Raccourcis globaux : Ctrl+K ouvre la palette, Échap ferme le panneau.
  useEffect(() => {
    const touche = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") {
        e.preventDefault();
        setPalette(true);
      } else if (e.key === "Escape" && !palette && panneau) {
        setPanneau(null);
      }
    };
    window.addEventListener("keydown", touche);
    return () => window.removeEventListener("keydown", touche);
  }, [palette, panneau]);

  const actionsRelance: ActionsRelance = useMemo(() => ({
    async copier(texte) {
      try {
        await navigator.clipboard.writeText(texte);
        return true;
      } catch {
        notifier("Le presse-papiers n'est pas accessible ici. Ouvrir le brouillon et le copier à la main.");
        return false;
      }
    },
    ouvrirOutlook: () =>
      notifier(pont.source === "demonstration"
        ? "Dans l'application, un message prérempli s'ouvre dans Outlook : relisez, puis envoyez vous-même."
        : "Message prérempli ouvert dans Outlook. Relisez, puis envoyez vous-même."),
    async reporter(id, jours) {
      const { reprise } = await pont.reporterRelance(id, jours);
      notifier(`Relance reportée de ${jours} jour${jours > 1 ? "s" : ""} ouvré${jours > 1 ? "s" : ""}, reprise le ${jourMois(reprise)}.`, () => void pont.annulerRelance(id));
    },
    async recue(id) {
      await pont.marquerRelanceRecue(id);
      notifier("Marqué comme reçu : l'attente est clôturée.", () => void pont.annulerRelance(id));
    },
    importer: () => aller("boite"),
  }), [pont, notifier, aller]);

  const commandes: Commande[] = useMemo(() => [
    { libelle: "Aller à Aujourd'hui", indice: "Navigation", executer: () => aller("aujourdhui") },
    { libelle: "Aller au Tableau de bord", indice: "Navigation", executer: () => aller("tableau") },
    { libelle: "Aller à la Boîte d'entrée", indice: "Navigation", executer: () => aller("boite") },
    { libelle: "Aller à la Réunion du lundi", indice: "Navigation", executer: () => aller("reunion") },
    { libelle: "Aller aux Relances", indice: "Navigation", executer: () => aller("relances") },
    { libelle: "Importer", indice: "Action", executer: () => aller("boite") },
    { libelle: "Créer une tâche", indice: "Ctrl Alt N", executer: () => notifier("La saisie rapide arrive en phase 1 : un titre suffira, le reste se complétera plus tard.") },
    { libelle: "Basculer clair et sombre", indice: "Affichage", executer: theme.basculer },
    ...(donnees?.projets ?? []).map((p) => ({ libelle: `Ouvrir ${p.nom}`, indice: p.client, executer: () => setPanneau(p.id) })),
  ], [aller, notifier, theme.basculer, donnees]);

  const aujourdhui = donnees?.aujourdhui;
  // Date de mise à jour des budgets la plus récente : les chiffres sont toujours datés (CDC §4).
  const majBudgets = donnees?.projets.map((p) => p.budget.majLe).filter((d): d is string => !!d).sort().at(-1);
  const fiche = donnees?.projets.find((p) => p.id === ficheId);
  const titres: Record<Ecran, [string, string]> = {
    aujourdhui: ["Aujourd'hui", aujourdhui ? `${jourLong(aujourdhui)} · dernier import : ${donnees?.dernierImport}` : ""],
    tableau: ["Tableau de bord", aujourdhui ? `${jourLong(aujourdhui)} · ${donnees?.projets.length} projets · ${majBudgets ? `budgets mis à jour le ${jourMois(majBudgets)}` : "aucun budget saisi"}` : ""],
    boite: ["Boîte d'entrée", "Déposer des mails, captures ou fichiers"],
    reunion: ["Réunion du lundi", "Dossier de la semaine, projet par projet"],
    relances: ["Relances", "Cinq cartes au maximum, triées par score. Le score n'est jamais caché."],
    fiche: [fiche?.nom ?? "Projet", fiche?.client ?? ""],
  };
  const [titre, sousTitre] = titres[ecran];
  const projetPanneau = donnees?.projets.find((p) => p.id === panneau);

  return (
    <div className="cockpit">
      <SpriteIcones />
      <a className="evitement" href="#contenu">Aller au contenu</a>
      <BarreLaterale
        ecran={ecran}
        aller={aller}
        projets={donnees?.projets ?? []}
        projetActif={panneau ?? (ecran === "fiche" ? ficheId : null)}
        ouvrirProjet={setPanneau}
        aClasser={0}
        relances={donnees?.relances.length ?? 0}
        piedDePage={pont.source === "demonstration" ? "Aperçu : données de démonstration" : `Dernier import : ${donnees?.dernierImport ?? "…"}`}
      />
      <main className="main" id="contenu" ref={contenu} tabIndex={-1}>
        <div className="wrap">
          <header className="top">
            <div style={{ display: "flex", flexDirection: "column", gap: 4 }}>
              {ecran === "fiche" && (
                <button className="link t4" onClick={() => aller("tableau")} style={{ display: "inline-flex", alignItems: "center", gap: 4 }}>
                  <Icone nom="back" petite />
                  Tableau de bord
                </button>
              )}
              <h1 className="t1">{titre}</h1>
              <p className="t4">{sousTitre}</p>
            </div>
            <div className="top-actions">
              <button className="btn" onClick={() => setPalette(true)} aria-keyshortcuts="Control+K">
                <Icone nom="search" />
                <span>Rechercher</span>
                <kbd>Ctrl K</kbd>
              </button>
              <button className="btn btn-icon tip tip-r" onClick={theme.basculer} aria-label={theme.libelle} data-tip={theme.libelle}>
                <Icone nom={theme.sombre ? "sun" : "moon"} />
              </button>
            </div>
          </header>

          {pont.source === "demonstration" && (
            <div className="banner demo-bandeau" role="note">
              <span className="t4">
                Aperçu de l'interface avec les données fictives des maquettes, au mardi 01/12/2026. Rien n'est enregistré ; imports, base chiffrée et fenêtre Windows arrivent dans l'application.
              </span>
            </div>
          )}

          {erreur && (
            <div className="banner" role="alert">
              <div className="txt">
                <Icone nom="alert" />
                <div>
                  <p className="strong">Les données n'ont pas pu être chargées.</p>
                  <p className="t4">Rien n'a été perdu. Vous pouvez réessayer maintenant.</p>
                </div>
              </div>
              <button className="btn btn-primary" onClick={recharger}>Réessayer</button>
            </div>
          )}

          {!donnees && lent && (
            <div style={{ display: "flex", flexDirection: "column", gap: 16 }} role="status" aria-label="Chargement en cours">
              <div className="skel" style={{ height: 24, width: 240 }} />
              <div className="grid4">{[0, 1, 2, 3].map((i) => <div key={i} className="skel" style={{ height: 136 }} />)}</div>
              <p className="t4">Analyse locale des données… quelques secondes.</p>
            </div>
          )}

          {donnees && ecran === "aujourdhui" && (
            <Aujourdhui
              donnees={donnees}
              filtreProjet={filtre}
              filtrer={setFiltre}
              ouvrirPanneau={setPanneau}
              ouvrirFiche={ouvrirFiche}
              allerTableau={() => aller("tableau")}
              marquerAction={(id, faite) => void pont.marquerAction(id, faite)}
              relances={actionsRelance}
            />
          )}
          {donnees && ecran === "tableau" && (
            <TableauDeBord
              donnees={donnees}
              ouvrirPanneau={setPanneau}
              allerAujourdhui={() => aller("aujourdhui")}
              allerRelances={() => aller("relances")}
              exporterCsv={(csv) => {
                navigator.clipboard?.writeText(csv).catch(() => {});
                notifier(pont.source === "demonstration"
                  ? "Dans l'application, le CSV est enregistré dans Documents. Ici, il a été copié dans le presse-papiers."
                  : "Budgets exportés en CSV dans le dossier Documents.");
              }}
            />
          )}
          {donnees && ecran === "relances" && <SectionRelances donnees={donnees} filtreProjet={null} detail actions={actionsRelance} />}
          {ecran === "boite" && (
            <AVenir titre="Boîte d'entrée" phase="phase 1" retour={() => aller("aujourdhui")} contenu={[
              "dépôt de .msg, .eml, .ics, .csv, .xlsx, captures et collage Ctrl+V ;",
              "analyse et OCR 100 % locaux, projet proposé, validation par Entrée, Tab pour passer au suivant ;",
              "dédoublonnage, règles de classement modifiables, annulation d'un import pendant 30 jours.",
            ]} />
          )}
          {ecran === "reunion" && (
            <AVenir titre="Réunion du lundi" phase="phase 2" retour={() => aller("aujourdhui")} contenu={[
              "dossier généré le vendredi à 16 h et le lundi à 7 h 30 ;",
              "parcours projet par projet avec chronomètre, notes, décisions et actions (Ctrl+Entrée) ;",
              "compte rendu en texte brut, PDF ou Word ; bloc « Travail fait avec Claude cette semaine ».",
            ]} />
          )}
          {ecran === "fiche" && fiche && (
            <AVenir titre={`Fiche de ${fiche.nom}`} phase="phase 1" retour={() => aller("aujourdhui")} contenu={[
              "vue d'ensemble, échanges, budget détaillé par ligne ;",
              "to-dos et recette (phase 2), onglet Claude (phase 2).",
            ]} />
          )}
        </div>
      </main>

      {projetPanneau && (
        <PanneauProjet projet={projetPanneau} fermer={() => setPanneau(null)} ouvrirFiche={() => ouvrirFiche(projetPanneau.id)} />
      )}
      {palette && <Palette commandes={commandes} fermer={() => setPalette(false)} />}
    </div>
  );
}
