import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { Instantane, Pont, Referentiel, VueBoite } from "./pont/contrat";
import { jourLong, jourMois } from "./format";
import { useTheme } from "./theme";
import { BarreLaterale, type Ecran } from "./composants/BarreLaterale";
import { Icone, SpriteIcones } from "./composants/Icones";
import { useNotifier } from "./composants/Notifications";
import { Palette, type Commande } from "./composants/Palette";
import { PanneauProjet } from "./composants/PanneauProjet";
import { Aujourdhui } from "./ecrans/Aujourdhui";
import { AVenir } from "./ecrans/AVenir";
import { BoiteEntree } from "./ecrans/BoiteEntree";
import { FicheProjet } from "./ecrans/FicheProjet";
import { Reglages } from "./ecrans/Reglages";
import { FormulaireProjet } from "./composants/Formulaires";
import { PremiersPas } from "./composants/PremiersPas";
import { ImportArchive } from "./composants/ImportArchive";
import { SaisieRapide } from "./composants/SaisieRapide";
import { Verrouillage } from "./composants/Verrouillage";
import { estFormatAccepte, lireFichiers, lotsDeFichiers } from "./fichiers";
import { Livraisons } from "./ecrans/Livraisons";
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

/** Boîte d'entrée, rechargée à chaque import ou traitement. */
function useBoite(pont: Pont, archives: boolean) {
  const [vue, setVue] = useState<VueBoite | null>(null);
  const charger = useCallback(() => {
    pont.boite(archives).then(setVue).catch(() => setVue(null));
  }, [pont, archives]);
  useEffect(() => {
    charger();
    return pont.abonner((e) => {
      if (e.type === "boite.modifiee" || e.type === "import.termine") charger();
    });
  }, [pont, charger]);
  return vue;
}

/** Un champ de saisie a le focus : les raccourcis globaux ne doivent pas l'interrompre. */
const saisieEnCours = (cible: EventTarget | null) =>
  cible instanceof HTMLElement && (cible.isContentEditable || ["INPUT", "TEXTAREA", "SELECT"].includes(cible.tagName));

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
  const [voirArchives, setVoirArchives] = useState(false);
  const boite = useBoite(pont, voirArchives);
  // Rappel de 9 h : « Importer les mails du matin » (CDC §10).
  useEffect(() => pont.abonner((e) => {
    if (e.type === "rappel.import" || e.type === "depot.importe") notifier(e.message);
    else if (e.type === "saisie.rapide") setSaisieRapide(true);
  }), [pont, notifier]);
  const [traites, setTraites] = useState(0);
  const [erreursImport, setErreursImport] = useState<string[]>([]);
  const [creation, setCreation] = useState<Referentiel | null>(null);
  const [cleFiche, setCleFiche] = useState(0);
  const [ongletFiche, setOngletFiche] = useState<"ensemble" | "echanges">("ensemble");
  const [ongletReglages, setOngletReglages] = useState<"profil" | "calendrier" | "clients">("profil");
  const [cleReglages, setCleReglages] = useState(0);
  const [archiveOuverte, setArchiveOuverte] = useState(false);
  const [saisieRapide, setSaisieRapide] = useState(false);
  const creerProjet = useCallback(() => {
    pont.referentiel().then(setCreation).catch(() => notifier("Le formulaire n'a pas pu s'ouvrir. Réessayer."));
  }, [pont, notifier]);

  const aller = useCallback((e: Ecran) => {
    setEcran(e);
    setPanneau(null);
    contenu.current?.scrollTo?.({ top: 0 });
  }, []);
  const ouvrirReglages = useCallback((onglet: "profil" | "calendrier" | "clients") => {
    setOngletReglages(onglet);
    setCleReglages((n) => n + 1);
    aller("reglages");
  }, [aller]);
  const ouvrirFiche = useCallback((id: string, onglet: "ensemble" | "echanges" = "ensemble") => {
    setOngletFiche(onglet);
    setFicheId(id);
    setCleFiche((n) => n + 1);
    aller("fiche");
  }, [aller]);

  const importer = useCallback(async (fichiers: FileList | File[]) => {
    aller("boite");
    const tous = Array.from(fichiers);
    const lisibles = tous.filter((f) => estFormatAccepte(f.name) || f.type.startsWith("image/"));
    const ignores = tous.length - lisibles.length;
    const erreurs: string[] = [];
    if (ignores > 0) erreurs.push(`${ignores} ${ignores > 1 ? "fichiers ignorés" : "fichier ignoré"} : format non lu (Cockpit lit .msg, .eml, .ics, .png, .jpg, .csv, .xlsx, .docx et .pdf).`);
    try {
      // Un dossier entier peut compter des milliers de mails : envoi par lots, avec la progression.
      const lots = lotsDeFichiers(lisibles);
      let nouveaux = 0;
      let doublons = 0;
      let faits = 0;
      let dernier = "";
      for (const lot of lots) {
        const resultat = await pont.importerFichiers(await lireFichiers(lot));
        erreurs.push(...resultat.erreurs);
        dernier = resultat.message;
        if (resultat.nouveaux !== undefined) nouveaux += resultat.nouveaux;
        if (resultat.doublons !== undefined) doublons += resultat.doublons;
        faits += lot.length;
        if (lots.length > 1 && faits < lisibles.length) notifier(`Import en cours : ${faits} fichiers sur ${lisibles.length}…`);
      }
      setErreursImport(erreurs);
      notifier(lots.length > 1 ? `${nouveaux} ${nouveaux > 1 ? "nouveaux" : "nouveau"}, ${doublons} ${doublons > 1 ? "doublons" : "doublon"} sur ${lisibles.length} fichiers` : dernier || "Aucun fichier à importer.");
    } catch (e) {
      setErreursImport([...erreurs, e instanceof Error ? e.message : "L'import n'a pas abouti. Réessayer."]);
    }
  }, [pont, notifier, aller]);

  const annulerDernier = useCallback(async () => {
    const resultat = await pont.annulerDernierClassement();
    if (resultat) {
      setTraites((n) => Math.max(0, n - 1));
      notifier(resultat.message);
    } else {
      notifier("Aucun classement à annuler.");
    }
  }, [pont, notifier]);

  // Glisser-déposer partout : un fichier lâché sur la fenêtre ouvre l'import (CDC §10).
  // Ctrl+V colle une capture ou un texte dans la boîte d'entrée (CDC §3, §14).
  useEffect(() => {
    const survoler = (e: DragEvent) => {
      if (e.dataTransfer?.types.includes("Files")) e.preventDefault();
    };
    const deposer = (e: DragEvent) => {
      if (!e.dataTransfer?.files.length) return;
      e.preventDefault();
      void importer(e.dataTransfer.files);
    };
    const coller = async (e: ClipboardEvent) => {
      if (saisieEnCours(e.target) || !e.clipboardData) return;
      const fichiers = Array.from(e.clipboardData.files);
      const texte = e.clipboardData.getData("text/plain");
      if (fichiers.length) {
        e.preventDefault();
        void importer(fichiers);
      } else if (texte.trim()) {
        e.preventDefault();
        aller("boite");
        const resultat = await pont.importerTexte(texte);
        setErreursImport(resultat.erreurs);
        notifier(resultat.message);
      }
    };
    window.addEventListener("dragover", survoler);
    window.addEventListener("drop", deposer);
    window.addEventListener("paste", coller);
    return () => {
      window.removeEventListener("dragover", survoler);
      window.removeEventListener("drop", deposer);
      window.removeEventListener("paste", coller);
    };
  }, [importer, pont, notifier, aller]);

  // Raccourcis globaux : Ctrl+K ouvre la palette, Échap ferme le panneau, Ctrl+Z annule le dernier classement.
  useEffect(() => {
    const touche = (e: KeyboardEvent) => {
      if (e.ctrlKey && e.altKey && e.key.toLowerCase() === "n") {
        e.preventDefault();
        setSaisieRapide(true);
      } else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") {
        e.preventDefault();
        setPalette(true);
      } else if (e.key === "Escape" && !palette && panneau) {
        setPanneau(null);
      } else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "z" && !saisieEnCours(e.target)) {
        e.preventDefault();
        void annulerDernier();
      }
    };
    window.addEventListener("keydown", touche);
    return () => window.removeEventListener("keydown", touche);
  }, [palette, panneau, annulerDernier]);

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

  const actionsLivraison = useMemo(() => ({
    async avancer(jalonId: string, etape: "pv-envoye" | "pv-signe" | "facturation-demandee" | "retour") {
      try {
        const r = await pont.executer({ type: "livraison.avancer", saisie: { jalonId, etape, date: null, numero: null } });
        notifier(r.message, etape === "retour" ? undefined : () => void pont.executer({ type: "livraison.avancer", saisie: { jalonId, etape: "retour", date: null, numero: null } }));
      } catch (e) {
        notifier(e instanceof Error ? e.message : "L'étape n'a pas pu être enregistrée. Réessayer.");
      }
    },
    async copier(texte: string) {
      await navigator.clipboard?.writeText(texte).then(() => notifier("Message copié : le coller dans un mail à votre collègue.")).catch(() => notifier("La copie n'a pas abouti. Sélectionner le texte et le copier à la main."));
    },
  }), [pont, notifier]);

  const commandes: Commande[] = useMemo(() => [
    { libelle: "Aller à Aujourd'hui", indice: "Navigation", executer: () => aller("aujourdhui") },
    { libelle: "Aller au Tableau de bord", indice: "Navigation", executer: () => aller("tableau") },
    { libelle: "Aller à la Boîte d'entrée", indice: "Navigation", executer: () => aller("boite") },
    { libelle: "Aller à la Réunion du lundi", indice: "Navigation", executer: () => aller("reunion") },
    { libelle: "Aller aux Livraisons", indice: "Navigation", executer: () => aller("livraisons") },
    { libelle: "Aller aux Relances", indice: "Navigation", executer: () => aller("relances") },
    { libelle: "Importer", indice: "Action", executer: () => aller("boite") },
    { libelle: "Créer un projet", indice: "Action", executer: creerProjet },
    { libelle: "Importer une archive Outlook (.pst)", indice: "Import", executer: () => { aller("boite"); setArchiveOuverte(true); } },
    { libelle: "Aller aux Réglages", indice: "Navigation", executer: () => ouvrirReglages("profil") },
    { libelle: "Saisir un congé", indice: "Réglages", executer: () => ouvrirReglages("calendrier") },
    { libelle: "Gérer les clients", indice: "Réglages", executer: () => ouvrirReglages("clients") },
    { libelle: "Basculer clair et sombre", indice: "Affichage", executer: theme.basculer },
    ...(donnees?.projets ?? []).map((p) => ({ libelle: `Ouvrir ${p.nom}`, indice: p.client, executer: () => ouvrirFiche(p.id) })),
  ], [aller, theme.basculer, donnees, creerProjet, ouvrirReglages, ouvrirFiche]);

  const rechercher = useCallback(async (texte: string): Promise<Commande[]> =>
    (await pont.rechercher(texte)).map((r) => ({
      libelle: r.titre,
      indice: `${r.projet}${r.date ? ` · ${jourMois(r.date)}` : ""}`,
      executer: () => ouvrirFiche(r.projetId, "echanges"),
    })), [pont, ouvrirFiche]);

  const aujourdhui = donnees?.aujourdhui;
  // Date de mise à jour des budgets la plus récente : les chiffres sont toujours datés (CDC §4).
  const majBudgets = donnees?.projets.filter((p) => p.suiviEnveloppe).map((p) => p.budget.majLe).filter((d): d is string => !!d).sort().at(-1);
  const fiche = donnees?.projets.find((p) => p.id === ficheId);
  const titres: Record<Ecran, [string, string]> = {
    aujourdhui: ["Aujourd'hui", aujourdhui ? `${jourLong(aujourdhui)} · dernier import : ${donnees?.dernierImport}` : ""],
    tableau: ["Tableau de bord", aujourdhui ? `${jourLong(aujourdhui)} · ${donnees?.projets.length} projets · ${majBudgets ? `enveloppes mises à jour le ${jourMois(majBudgets)}` : "aucune enveloppe saisie"}` : ""],
    boite: ["Boîte d'entrée", boite ? (boite.total ? `${boite.total} élément${boite.total > 1 ? "s" : ""} à valider` : "Rien à classer") : ""],
    reunion: ["Réunion du lundi", "Dossier de la semaine, projet par projet"],
    livraisons: ["Livraisons", "Taux de préparation, verrouillage et forçage motivé de chaque livraison à venir"],
    relances: ["Relances", "Cinq cartes au maximum, triées par score. Le score n'est jamais caché."],
    fiche: [fiche?.nom ?? "Projet", fiche?.client ?? ""],
    reglages: ["Réglages", "Profil, calendrier, clients, règles de classement et imports"],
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
        creerProjet={creerProjet}
        aClasser={boite?.total ?? 0}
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
                Aperçu avec des données fictives sur vos 7 clients AidPortfolio, au mardi 01/12/2026 : tickets, lots et échanges sont inventés. Rien n'est enregistré ; imports, base chiffrée et fenêtre Windows arrivent dans l'application.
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

          {donnees && donnees.projets.length === 0 && (ecran === "aujourdhui" || ecran === "tableau") && (
            <PremiersPas pont={pont} ouvrirProfil={() => ouvrirReglages("profil")} creerClient={() => ouvrirReglages("clients")} creerProjet={creerProjet} />
          )}
          {donnees && donnees.projets.length > 0 && ecran === "aujourdhui" && (
            <Aujourdhui
              donnees={donnees}
              filtreProjet={filtre}
              filtrer={setFiltre}
              ouvrirPanneau={setPanneau}
              ouvrirFiche={ouvrirFiche}
              allerTableau={() => aller("tableau")}
              marquerAction={(id, faite) => void pont.marquerAction(id, faite)}
              relances={actionsRelance}
              livraisons={actionsLivraison}
            />
          )}
          {donnees && donnees.projets.length > 0 && ecran === "tableau" && (
            <TableauDeBord
              donnees={donnees}
              ouvrirPanneau={setPanneau}
              allerAujourdhui={() => aller("aujourdhui")}
              allerRelances={() => aller("relances")}
              creerProjet={creerProjet}
              exporterCsv={(csv) => {
                navigator.clipboard?.writeText(csv).catch(() => {});
                pont.exporterFichier(`enveloppes-${donnees?.aujourdhui ?? "export"}.csv`, csv)
                  .then((r) => notifier(r.message))
                  .catch(() => notifier("Enveloppes copiées au format CSV : coller (Ctrl+V) dans Excel ou dans un fichier texte."));
              }}
            />
          )}
          {ecran === "livraisons" && <Livraisons pont={pont} />}
          {donnees && ecran === "relances" && <SectionRelances donnees={donnees} filtreProjet={null} detail actions={actionsRelance} />}
          {ecran === "boite" && erreursImport.length > 0 && (
            <div className="banner" role="alert">
              <div className="txt">
                <Icone nom="alert" />
                <div>{erreursImport.map((m) => <p key={m}>{m}</p>)}</div>
              </div>
              <button className="btn" onClick={() => setErreursImport([])}>Ignorer</button>
            </div>
          )}
          {ecran === "boite" && boite && (
            <BoiteEntree
              vue={boite}
              archives={voirArchives}
              basculerArchives={setVoirArchives}
              traites={traites}
              importer={(f) => void importer(f)}
              importerArchive={() => setArchiveOuverte(true)}
              valider={async (id, projetId, attente) => {
                const r = await pont.validerElement(id, projetId, attente);
                setTraites((n) => n + 1);
                notifier(r.regleCreee ? `${r.message} ${r.regleCreee}` : r.message, () => void annulerDernier());
              }}
              ignorer={async (id) => {
                const r = await pont.ignorerElement(id);
                setTraites((n) => n + 1);
                notifier(r.message, () => void annulerDernier());
              }}
              annulerDernier={() => void annulerDernier()}
              rangerSurs={async () => {
                const r = await pont.rangerSurs();
                notifier(r.message);
              }}
              annulerRangement={async () => {
                const r = await pont.annulerRangementAuto();
                notifier(r.message);
              }}
            />
          )}
          {ecran === "reglages" && donnees && (
            <Reglages key={cleReglages} pont={pont} aujourdhui={donnees.aujourdhui} ouvrirFiche={(id) => ouvrirFiche(id)} ongletInitial={ongletReglages} />
          )}
          {ecran === "reunion" && (
            <AVenir titre="Réunion du lundi" phase="phase 2" retour={() => aller("aujourdhui")} contenu={[
              "dossier généré le vendredi à 16 h et le lundi à 7 h 30 ;",
              "parcours projet par projet avec chronomètre, notes, décisions et actions (Ctrl+Entrée) ;",
              "compte rendu en texte brut, PDF ou Word ; bloc « Travail fait avec Claude cette semaine ».",
            ]} />
          )}
          {ecran === "fiche" && ficheId && donnees && (
            <FicheProjet key={`${ficheId}-${cleFiche}`} pont={pont} projetId={ficheId} aujourdhui={donnees.aujourdhui} ongletInitial={ongletFiche} />
          )}
        </div>
      </main>

      {projetPanneau && (
        <PanneauProjet projet={projetPanneau} fermer={() => setPanneau(null)} ouvrirFiche={() => ouvrirFiche(projetPanneau.id)} />
      )}
      {palette && <Palette commandes={commandes} fermer={() => setPalette(false)} rechercher={rechercher} />}
      {saisieRapide && <SaisieRapide pont={pont} fermer={() => setSaisieRapide(false)} />}
      <Verrouillage />
      {archiveOuverte && donnees && (
        <ImportArchive
          pont={pont}
          aujourdhui={donnees.aujourdhui}
          fermer={() => setArchiveOuverte(false)}
          termine={(message, erreurs) => {
            setArchiveOuverte(false);
            setErreursImport(erreurs);
            notifier(message);
          }}
        />
      )}
      {creation && (
        <FormulaireProjet
          pont={pont}
          projet={null}
          clients={creation.clients}
          methodes={creation.methodes}
          fermer={() => setCreation(null)}
          termine={(r) => {
            setCreation(null);
            notifier(r.message);
            if (r.id) ouvrirFiche(r.id);
          }}
        />
      )}
    </div>
  );
}
