import { useState } from "react";
import type {
  AbsenceFiche, AvenantFiche, ClientFiche, EtapeLot, TestFiche, FicheProjet, JalonFiche, Lot, Methode, ModeProjet, Pont, Priorite, Reglages, ResultatSaisie, StatutProjet, TacheFiche,
} from "../pont/contrat";
import { ETAPES_LOT } from "../format";
import { estLivrable, libellePv, typeDePv } from "../livraisons";
import { CaseACocher, ChampChoix, ChampTexte, PanneauFormulaire, lireNombre } from "./Formulaire";

interface Commun {
  pont: Pont;
  fermer: () => void;
  /** Après un enregistrement réussi : message à afficher et identifiant créé ou modifié. */
  termine: (resultat: ResultatSaisie) => void;
  supprimer?: () => void;
}

/** Liste de choix du module, si le projet en a (décision A32). */
function ChampModule({ id, modules, valeur, changer }: { id: string; modules: string[]; valeur: string; changer: (v: string) => void }) {
  if (modules.length === 0) return null;
  return (
    <ChampChoix id={id} champ="module" libelle="Module" valeur={valeur} changer={changer}
      options={[{ valeur: "", libelle: "Tout le projet" }, ...modules.map((m) => ({ valeur: m, libelle: m }))]} />
  );
}

const nombreOuZero = (v: string) => (Number.isNaN(lireNombre(v)) ? 0 : lireNombre(v));
const texte = (n: number) => String(n).replace(".", ",");

/** Création ou modification d'un projet : client, méthode, budget, seuils de santé, mots-clés, lien Claude. */
export function FormulaireProjet(props: Commun & { projet: FicheProjet | null; clients: ClientFiche[]; methodes: Methode[] }) {
  const p = props.projet;
  const [nom, setNom] = useState(p?.nom ?? "");
  const [clientId, setClientId] = useState(p?.clientId ?? props.clients[0]?.id ?? "");
  const [methode, setMethode] = useState(p?.methode ?? "Libre");
  const [mode, setMode] = useState<ModeProjet>(p?.mode ?? "");
  const [modules, setModules] = useState((p?.modules ?? []).join(", "));
  const [statut, setStatut] = useState<StatutProjet>(p?.statut ?? "actif");
  const [budget, setBudget] = useState(texte(p?.budgetInitial ?? 0));
  const [motsCles, setMotsCles] = useState((p?.motsCles ?? []).join(", "));
  const [lien, setLien] = useState(p?.lienClaude ?? "");
  const [alerte, setAlerte] = useState(String(p?.seuils.seuilAlerte ?? 85));
  const [critique, setCritique] = useState(String(p?.seuils.seuilCritique ?? 100));
  const [proche, setProche] = useState(String(p?.seuils.joursEcheanceProche ?? 5));
  const [retard, setRetard] = useState(p?.seuils.tachesEnRetard ?? true);

  return (
    <PanneauFormulaire
      titre={p ? `Modifier « ${p.nom} »` : "Créer un projet"}
      sousTitre={p ? undefined : "Le planning se construit ensuite dans la fiche : jalons, lots, tâches."}
      libelleEnregistrer={p ? "Enregistrer" : "Créer le projet"}
      fermer={props.fermer}
      supprimer={props.supprimer}
      apresEnregistrement={props.termine}
      enregistrer={() => props.pont.executer({
        type: "projet.enregistrer",
        saisie: {
          id: p?.id ?? null, nom, clientId, methode, statut, budgetInitial: nombreOuZero(budget),
          motsCles: motsCles.split(/[,;]/).map((m) => m.trim()).filter(Boolean), lienClaude: lien.trim() || null,
          seuilAlerte: nombreOuZero(alerte), seuilCritique: nombreOuZero(critique), joursEcheanceProche: nombreOuZero(proche), tachesEnRetard: retard,
          mode, modules: modules.split(/[,;]/).map((m) => m.trim()).filter(Boolean),
        },
      })}
    >
      <ChampTexte id="projet-nom" champ="nom" libelle="Nom du projet" info="Étape 3 : un projet par client. Le sigle du client suffit (ACF, RSF…)." valeur={nom} changer={setNom} requis aide="Le sigle du client suffit, par exemple « ACF »." />
      {props.clients.length === 0 ? (
        <p className="t4">Aucun client n'est encore saisi. Créer d'abord le client dans Réglages, Clients.</p>
      ) : (
        <ChampChoix id="projet-client" champ="clientId" libelle="Client" info="Un projet appartient à un client. Créer d'abord le client dans Réglages, Clients (étape 2)." valeur={clientId} changer={setClientId}
          options={props.clients.map((c) => ({ valeur: c.id, libelle: c.nom }))} />
      )}
      <div className="duo">
        <ChampChoix id="projet-mode" champ="mode" libelle="Mode" info="Run : support et évolutions, avec suivi de l'enveloppe d'évolutions. Build : estimé et vendu tel quel, sans suivi de budget." valeur={mode} changer={(v) => setMode(v as ModeProjet)}
          options={[{ valeur: "", libelle: "Non précisé" }, { valeur: "run", libelle: "Run (support et évolutions)" }, { valeur: "build", libelle: "Build (déploiement)" }]} />
        <ChampTexte id="projet-modules" champ="modules" libelle="Modules" info="À remplir seulement si le client a des sous-projets (AMS et PIFI pour ACF). Sinon, laisser vide." valeur={modules} changer={setModules}
          aide="Séparés par des virgules, par exemple : AMS, PIFI" />
      </div>
      <div className="duo">
        <ChampChoix id="projet-methode" champ="methode" libelle="Méthode" info="Libre suffit pour démarrer. Les autres méthodes arrivent en phase 2." valeur={methode} changer={setMethode}
          aide="Libre : jalons et tâches, sans structure imposée."
          options={props.methodes.map((m) => ({ valeur: m.nom, libelle: m.disponible ? m.nom : `${m.nom} (${m.precision.toLowerCase()})`, desactivee: !m.disponible }))} />
        <ChampChoix id="projet-statut" champ="statut" libelle="Statut" info="Seuls les projets actifs apparaissent au tableau de bord. Un projet terminé ou archivé reste consultable." valeur={statut} changer={(v) => setStatut(v as StatutProjet)}
          options={[{ valeur: "actif", libelle: "Actif" }, { valeur: "termine", libelle: "Terminé" }, { valeur: "archive", libelle: "Archivé" }]} />
      </div>
      <ChampTexte id="projet-budget" champ="budgetInitial" libelle="Budget initial (jours)" info="Run : laisser 0, l'enveloppe est alors la somme des lots d'évolutions signés. Build : sans effet." valeur={budget} changer={setBudget}
        aide="En run, laisser 0 : le prévu est alors la somme des lots d'évolutions." />
      <ChampTexte id="projet-mots" champ="motsCles" libelle="Mots-clés pour reconnaître ce projet à l'import" info="Mots ou codes qui reviennent dans les mails et tickets du projet (clé Jira, nom d'application). Ils aident à proposer le bon projet à l'import." valeur={motsCles} changer={setMotsCles}
        aide="Séparés par des virgules, par exemple : DC-07, facturation" />
      <ChampTexte id="projet-lien" champ="lienClaude" libelle="Lien vers le projet Claude (facultatif)" info="Facultatif : adresse du projet Claude lié à celui-ci." type="url" valeur={lien} changer={setLien} />
      <fieldset className="formulaire" style={{ border: 0, padding: 0, margin: 0 }}>
        <legend className="t4" style={{ marginBottom: 8 }}>Seuils de santé</legend>
        <div className="trio">
          <ChampTexte id="projet-alerte" champ="seuilAlerte" libelle="Orange au-delà de (%)" info="Part de l'enveloppe consommée à partir de laquelle la santé passe à l'orange (85 % conseillé). Sans effet en Build." valeur={alerte} changer={setAlerte} />
          <ChampTexte id="projet-critique" champ="seuilCritique" libelle="Rouge au-delà de (%)" info="Part consommée à partir de laquelle la santé passe au rouge (100 % : l'enveloppe est épuisée)." valeur={critique} changer={setCritique} />
          <ChampTexte id="projet-proche" champ="joursEcheanceProche" libelle="Échéance proche (jours ouvrés)" info="Une échéance plus proche que ce nombre de jours ouvrés, avec des tâches encore ouvertes, passe le projet à l'orange." valeur={proche} changer={setProche} />
        </div>
        <CaseACocher id="projet-retard" libelle="Compter les tâches en retard" aide="orange, rouge si prioritaire" coche={retard} changer={setRetard} />
      </fieldset>
    </PanneauFormulaire>
  );
}

export function FormulaireJalon(props: Commun & { projetId: string; jalon: JalonFiche | null; aujourdhui: string; modules: string[]; moduleParDefaut: string; devis: AvenantFiche[] }) {
  const j = props.jalon;
  const [typePv, setTypePv] = useState<"" | "recette" | "mep">(j?.typePvChoisi ?? "");
  const [devisId, setDevisId] = useState(j?.devisId ?? "");
  const [sansPv, setSansPv] = useState(j?.sansPv ?? false);
  const [facturable, setFacturable] = useState(j?.facturable ?? true);
  const [module, setModule] = useState(j?.module ?? props.moduleParDefaut);
  const [libelle, setLibelle] = useState(j?.libelle ?? "");
  const [date, setDate] = useState(j?.date ?? props.aujourdhui);
  const [type, setType] = useState<"jalon" | "livraison">(j?.type ?? "jalon");
  const [atteint, setAtteint] = useState(j?.atteint ?? false);
  return (
    <PanneauFormulaire
      titre={j ? "Modifier le jalon" : "Ajouter un jalon"}
      fermer={props.fermer}
      supprimer={props.supprimer}
      apresEnregistrement={props.termine}
      enregistrer={({ confirmer, date: proposee }) => {
        if (proposee) setDate(proposee);
        return props.pont.executer({
          type: "jalon.enregistrer",
          saisie: { id: j?.id ?? null, projetId: props.projetId, libelle, date: proposee ?? date, type, atteint, confirmerJourNonOuvre: confirmer, module: module || null, typePv: typePv || null, devisId: devisId || null, sansPv, facturable },
        });
      }}
    >
      <ChampTexte id="jalon-libelle" champ="libelle" libelle="Libellé" valeur={libelle} changer={setLibelle} aide="Par exemple : COPIL trimestriel, PV de recette AMS 2026-2, MEP PIFI – lot 2026-2" />
      <ChampModule id="jalon-module" modules={props.modules} valeur={module} changer={setModule} />
      <div className="duo">
        <ChampTexte id="jalon-date" champ="date" libelle="Date" type="date" valeur={date} changer={setDate} />
        <ChampChoix id="jalon-type" champ="type" libelle="Type" info="MEP : mise en production. Jalon : toute autre date clé (COPIL, recette, PV de recette)." valeur={type} changer={(v) => setType(v as "jalon" | "livraison")}
          options={[{ valeur: "jalon", libelle: "Jalon (COPIL, recette, PV…)" }, { valeur: "livraison", libelle: "MEP (mise en production)" }]} />
      </div>
      {j && <CaseACocher id="jalon-atteint" libelle="Jalon atteint" coche={atteint} changer={setAtteint} />}
      {estLivrable(libelle, type) && (
        <fieldset className="champ-groupe" style={{ border: 0, padding: 0, margin: 0, display: "flex", flexDirection: "column", gap: 12 }}>
          <legend className="t4" style={{ marginBottom: 8 }}>Livraison : PV et facturation</legend>
          <p className="t4">Une livraison appelle un PV. Une fois le PV signé, Cockpit vous rappelle de prévenir la facturation.</p>
          <ChampChoix id="jalon-typepv" champ="typePv" libelle="PV attendu" info="PV de recette : livraison en recette chez le client. PV de MEP : mise en production. Laisser sur Automatique pour que Cockpit le déduise du libellé."
            valeur={typePv} changer={(v) => setTypePv(v as "" | "recette" | "mep")}
            options={[{ valeur: "", libelle: `Automatique (${libellePv(typeDePv(libelle, type, null))})` }, { valeur: "recette", libelle: "PV de recette" }, { valeur: "mep", libelle: "PV de MEP" }]} />
          <ChampChoix id="jalon-devis" champ="devisId" libelle="Devis" info="Le devis dont relève cette livraison. Ajoutez d'abord le devis dans l'onglet Enveloppe, avec son numéro."
            valeur={devisId} changer={setDevisId}
            options={[{ valeur: "", libelle: props.devis.length ? "Aucun devis lié" : "Aucun devis dans ce projet" }, ...props.devis.map((d) => ({ valeur: d.id, libelle: d.numero ? `${d.numero} · ${d.libelle}` : d.libelle }))]} />
          <CaseACocher id="jalon-sanspv" libelle="Pas de PV pour cette livraison" aide="aucun rappel de PV ni de facturation" coche={sansPv} changer={setSansPv} />
          <CaseACocher id="jalon-facturable" libelle="Livraison facturable" aide="décocher si rien n'est à facturer" coche={facturable} changer={setFacturable} />
        </fieldset>
      )}
    </PanneauFormulaire>
  );
}

export function FormulaireLot(props: Commun & { projetId: string; lot: Lot | null; modules: string[]; moduleParDefaut: string }) {
  const l = props.lot;
  const [module, setModule] = useState(l?.module ?? props.moduleParDefaut);
  const [libelle, setLibelle] = useState(l?.libelle ?? "");
  const [etape, setEtape] = useState<EtapeLot>(l?.etape ?? "souhaits");
  const [etiquette, setEtiquette] = useState(l?.etiquette ?? "");
  const [prevu, setPrevu] = useState(texte(l?.prevu ?? 0));
  const [consomme, setConsomme] = useState(texte(l?.consomme ?? 0));
  const [reste, setReste] = useState(texte(l?.resteAFaire ?? 0));
  return (
    <PanneauFormulaire
      titre={l ? `Modifier « ${l.libelle} »` : "Ajouter un lot d'évolutions"}
      sousTitre="En jours. Le lot suit le process : souhaits du client, estimation interne, validation du client, devis. Seuls les lots signés comptent dans l'enveloppe. Une estimation à valider ou un devis transmis ouvre une attente client."
      fermer={props.fermer}
      supprimer={props.supprimer}
      apresEnregistrement={props.termine}
      enregistrer={() => props.pont.executer({
        type: "lot.enregistrer",
        saisie: { id: l?.id ?? null, projetId: props.projetId, libelle, prevu: nombreOuZero(prevu), consomme: nombreOuZero(consomme), resteAFaire: nombreOuZero(reste), module: module || null, etape, etiquette: etiquette.trim() || null },
      })}
    >
      <ChampTexte id="lot-libelle" champ="libelle" libelle="Libellé" valeur={libelle} changer={setLibelle} aide="Par exemple : Lot d'évolutions AMS 2027-1" />
      <ChampChoix id="lot-etape" champ="etape" libelle="Étape" info="Suit le process : souhaits du client, estimation interne, validation du client, devis, signature. Seuls les lots signés comptent dans l'enveloppe." valeur={etape} changer={(v) => setEtape(v as EtapeLot)}
        options={ETAPES_LOT.map((e) => ({ valeur: e.valeur, libelle: e.libelle }))} />
      <ChampTexte id="lot-etiquette" champ="etiquette" libelle="Étiquette Jira du lot" info="Étiquette posée sur les tickets du lot dans Jira : elle sert à compter ses tickets ouverts." valeur={etiquette} changer={setEtiquette}
        aide="Les tickets portant cette étiquette sont comptés dans le lot. Par exemple : RSF_2027-1" />
      <ChampModule id="lot-module" modules={props.modules} valeur={module} changer={setModule} />
      <div className="trio">
        <ChampTexte id="lot-prevu" champ="prevu" libelle="Prévu (chiffrage)" info="Jours estimés pour ce lot." valeur={prevu} changer={setPrevu} />
        <ChampTexte id="lot-consomme" champ="consomme" libelle="Consommé" valeur={consomme} changer={setConsomme} />
        <ChampTexte id="lot-reste" champ="resteAFaire" libelle="Reste à faire" valeur={reste} changer={setReste} />
      </div>
    </PanneauFormulaire>
  );
}

export function FormulaireTest(props: Commun & { projetId: string; test: TestFiche | null; livraisons: JalonFiche[] }) {
  const t = props.test;
  const [titre, setTitre] = useState(t?.titre ?? "");
  const [livraisonId, setLivraisonId] = useState(t?.livraisonId ?? "");
  const [scenario, setScenario] = useState(t?.scenario ?? "");
  const [attendu, setAttendu] = useState(t?.resultatAttendu ?? "");
  const [obtenu, setObtenu] = useState(t?.resultatObtenu ?? "");
  const [exigence, setExigence] = useState(t?.exigence ?? "");
  const [version, setVersion] = useState(t?.versionTestee ?? "");
  return (
    <PanneauFormulaire
      titre={t ? "Modifier le test" : "Ajouter un test de recette"}
      sousTitre="Un test KO crée une tâche de correction ; une fois corrigée, il repasse en revalidation."
      fermer={props.fermer}
      supprimer={props.supprimer}
      apresEnregistrement={props.termine}
      enregistrer={() => props.pont.executer({
        type: "test.enregistrer",
        saisie: { id: t?.id ?? null, projetId: props.projetId, livraisonId: livraisonId || null, titre, scenario, resultatAttendu: attendu, resultatObtenu: obtenu, exigence: exigence.trim() || null, versionTestee: version.trim() || null },
      })}
    >
      <ChampTexte id="test-titre" champ="titre" libelle="Titre du test" valeur={titre} changer={setTitre} aide="Par exemple : Export des engagements PIFI multi-bailleurs" />
      <ChampChoix id="test-livraison" champ="livraisonId" libelle="Livraison" info="La livraison que ce test conditionne : elle ne pourra être déclarée prête que si ses tests sont OK (ou en forçant, avec un motif)."
        valeur={livraisonId} changer={setLivraisonId}
        options={[{ valeur: "", libelle: props.livraisons.length ? "Aucune livraison" : "Aucune livraison dans ce projet" }, ...props.livraisons.map((l) => ({ valeur: l.id, libelle: l.libelle }))]} />
      <ChampTexte id="test-scenario" champ="scenario" libelle="Scénario" valeur={scenario} changer={setScenario} aide="Les étapes à jouer, en une phrase." />
      <ChampTexte id="test-attendu" champ="resultatAttendu" libelle="Résultat attendu" valeur={attendu} changer={setAttendu} />
      <ChampTexte id="test-obtenu" champ="resultatObtenu" libelle="Résultat obtenu" valeur={obtenu} changer={setObtenu} />
      <div className="duo">
        <ChampTexte id="test-exigence" champ="exigence" libelle="Exigence couverte" info="Le ticket ou l'exigence que ce test vérifie (par exemple 4512)." valeur={exigence} changer={setExigence} />
        <ChampTexte id="test-version" champ="versionTestee" libelle="Version testée" valeur={version} changer={setVersion} aide="Par exemple : 1.3.0.0" />
      </div>
    </PanneauFormulaire>
  );
}

export function FormulaireAvenant(props: Commun & { projetId: string; avenant: AvenantFiche | null }) {
  const a = props.avenant;
  const [nature, setNature] = useState<"devis" | "avenant">(a?.nature ?? "devis");
  const [libelle, setLibelle] = useState(a?.libelle ?? "");
  const [jours, setJours] = useState(texte(a?.jours ?? 0));
  const [signe, setSigne] = useState(a?.signe ?? false);
  const [numero, setNumero] = useState(a?.numero ?? "");
  const [dateDevis, setDateDevis] = useState(a?.dateDevis ?? "");
  const [montant, setMontant] = useState(a?.montantEuros === null || a?.montantEuros === undefined ? "" : texte(a.montantEuros));
  return (
    <PanneauFormulaire
      titre={a ? "Modifier le devis ou l'avenant" : "Ajouter un devis ou un avenant"}
      sousTitre="Seuls les devis et avenants signés s'ajoutent au budget prévu."
      fermer={props.fermer}
      supprimer={props.supprimer}
      apresEnregistrement={props.termine}
      enregistrer={() => props.pont.executer({ type: "avenant.enregistrer", saisie: { id: a?.id ?? null, projetId: props.projetId, libelle, jours: nombreOuZero(jours), signe, nature, numero: numero.trim() || null, dateDevis: dateDevis || null, montantEuros: montant.trim() === "" ? null : nombreOuZero(montant) } })}
    >
      <ChampChoix id="avenant-nature" champ="nature" libelle="Nature" valeur={nature} changer={(v) => setNature(v as "devis" | "avenant")}
        options={[{ valeur: "devis", libelle: "Devis" }, { valeur: "avenant", libelle: "Avenant" }]} />
      <ChampTexte id="avenant-libelle" champ="libelle" libelle="Libellé" valeur={libelle} changer={setLibelle} aide="Par exemple : Évolutions 2027 – suivi des formations" />
      <ChampTexte id="avenant-numero" champ="numero" libelle="Numéro du devis" info="Le numéro imprimé sur le devis (« D-2026-014 »). Les PV le rappellent : il sert à relier chaque livraison à son devis."
        valeur={numero} changer={setNumero} aide="Par exemple : D-2026-014" />
      <div className="duo">
        <ChampTexte id="avenant-jours" champ="jours" libelle="Jours" valeur={jours} changer={setJours} />
        <ChampTexte id="avenant-montant" champ="montantEuros" libelle="Montant (€, facultatif)" valeur={montant} changer={setMontant} />
      </div>
      <ChampTexte id="avenant-date" champ="dateDevis" libelle="Date du devis" type="date" valeur={dateDevis} changer={setDateDevis} />
      <CaseACocher id="avenant-signe" libelle="Signé par le client" coche={signe} changer={setSigne} />
    </PanneauFormulaire>
  );
}

export function FormulaireTache(props: Commun & { projetId: string | null; tache: TacheFiche | null; modules: string[]; moduleParDefaut: string }) {
  const t = props.tache;
  const [module, setModule] = useState(t?.module ?? props.moduleParDefaut);
  const [titre, setTitre] = useState(t?.titre ?? "");
  const [echeance, setEcheance] = useState(t?.echeance ?? "");
  const [priorite, setPriorite] = useState<Priorite>(t?.priorite ?? "normale");
  const [faite, setFaite] = useState(t?.faite ?? false);
  return (
    <PanneauFormulaire
      titre={t ? "Modifier la tâche" : "Ajouter une tâche"}
      sousTitre={t?.reference ? `Ticket ${t.reference}${t.statut ? ` · ${t.statut}` : ""} : un réimport de l'export mettra cette tâche à jour.` : undefined}
      fermer={props.fermer}
      supprimer={props.supprimer}
      apresEnregistrement={props.termine}
      enregistrer={({ confirmer, date }) => {
        if (date) setEcheance(date);
        return props.pont.executer({
          type: "tache.enregistrer",
          saisie: { id: t?.id ?? null, projetId: props.projetId, titre, echeance: (date ?? echeance) || null, priorite, faite, confirmerJourNonOuvre: confirmer, module: module || null },
        });
      }}
    >
      <ChampTexte id="tache-titre" champ="titre" libelle="Titre" valeur={titre} changer={setTitre} />
      <ChampModule id="tache-module" modules={props.modules} valeur={module} changer={setModule} />
      <div className="duo">
        <ChampTexte id="tache-echeance" champ="echeance" libelle="Échéance (facultative)" type="date" valeur={echeance} changer={setEcheance} />
        <ChampChoix id="tache-priorite" champ="priorite" libelle="Priorité" valeur={priorite} changer={(v) => setPriorite(v as Priorite)}
          options={[{ valeur: "haute", libelle: "Haute" }, { valeur: "normale", libelle: "Normale" }, { valeur: "basse", libelle: "Basse" }]} />
      </div>
      {t && <CaseACocher id="tache-faite" libelle="Tâche faite" coche={faite} changer={setFaite} />}
    </PanneauFormulaire>
  );
}

export function FormulaireClient(props: Commun & { client: ClientFiche | null }) {
  const c = props.client;
  const [nom, setNom] = useState(c?.nom ?? "");
  const [domaines, setDomaines] = useState((c?.domaines ?? []).join(", "));
  const [poids, setPoids] = useState(String(c?.poids ?? 3));
  const [delai, setDelai] = useState(String(c?.delaiRelance ?? 3));
  return (
    <PanneauFormulaire
      titre={c ? `Modifier « ${c.nom} »` : "Ajouter un client"}
      sousTitre="Les domaines servent à reconnaître les mails du client à l'import."
      fermer={props.fermer}
      supprimer={props.supprimer}
      apresEnregistrement={props.termine}
      enregistrer={() => props.pont.executer({
        type: "client.enregistrer",
        saisie: { id: c?.id ?? null, nom, domaines: domaines.split(/[,;\s]+/).filter(Boolean), poids: nombreOuZero(poids), delaiRelance: nombreOuZero(delai) },
      })}
    >
      <ChampTexte id="client-nom" champ="nom" libelle="Nom du client" valeur={nom} changer={setNom} />
      <ChampTexte id="client-domaines" champ="domaines" libelle="Domaines de messagerie" info="Étape 2 : la partie après le @ des adresses de ce client. Elle sert à reconnaître ses mails à l'import." valeur={domaines} changer={setDomaines}
        aide="La partie après @, séparés par des virgules : cordier-logistique.fr, cordier.com" />
      <div className="duo">
        <ChampChoix id="client-poids" champ="poids" libelle="Poids du client" info="De 1 à 5 : plus il est élevé, plus les relances de ce client passent en premier." valeur={poids} changer={setPoids}
          aide="Compte pour 15 % dans le score de relance."
          options={[1, 2, 3, 4, 5].map((n) => ({ valeur: String(n), libelle: `${n}${n === 1 ? " (faible)" : n === 5 ? " (stratégique)" : ""}` }))} />
        <ChampTexte id="client-delai" champ="delaiRelance" libelle="Délai de relance (jours ouvrés)" info="Jours ouvrés d'attente de ce client avant de proposer une relance." valeur={delai} changer={setDelai} />
      </div>
    </PanneauFormulaire>
  );
}

export function FormulaireAbsence(props: Commun & { absence: AbsenceFiche | null; aujourdhui: string }) {
  const a = props.absence;
  const [debut, setDebut] = useState(a?.debut ?? props.aujourdhui);
  const [fin, setFin] = useState(a?.fin ?? props.aujourdhui);
  const [type, setType] = useState<"conge" | "rtt" | "autre">(a?.type ?? "conge");
  const [apresMidi, setApresMidi] = useState(a?.debutApresMidi ?? false);
  const [midi, setMidi] = useState(a?.finMidi ?? false);
  return (
    <PanneauFormulaire
      titre={a ? "Modifier l'absence" : "Saisir un congé"}
      sousTitre="Les délais et échéances se comptent hors congés ; les attentes client continuent de vieillir."
      fermer={props.fermer}
      supprimer={props.supprimer}
      apresEnregistrement={props.termine}
      enregistrer={() => props.pont.executer({
        type: "absence.enregistrer",
        saisie: { id: a?.id ?? null, debut, fin, type, debutApresMidi: apresMidi, finMidi: midi },
      })}
    >
      <ChampChoix id="absence-type" champ="type" libelle="Type" valeur={type} changer={(v) => setType(v as "conge" | "rtt" | "autre")}
        options={[{ valeur: "conge", libelle: "Congé" }, { valeur: "rtt", libelle: "RTT" }, { valeur: "autre", libelle: "Autre absence" }]} />
      <div className="duo">
        <ChampTexte id="absence-debut" champ="debut" libelle="Premier jour" type="date" valeur={debut} changer={setDebut} />
        <ChampTexte id="absence-fin" champ="fin" libelle="Dernier jour" type="date" valeur={fin} changer={setFin} />
      </div>
      <CaseACocher id="absence-apres-midi" libelle="Le premier jour, absent l'après-midi seulement" coche={apresMidi} changer={setApresMidi} />
      <CaseACocher id="absence-midi" libelle="Le dernier jour, absent le matin seulement" coche={midi} changer={setMidi} />
    </PanneauFormulaire>
  );
}

export function FormulaireProfil(props: Commun & { reglages: Reglages }) {
  const r = props.reglages;
  const [nom, setNom] = useState(r.nom);
  const [adresses, setAdresses] = useState(r.adresses.join(", "));
  const [pentecote, setPentecote] = useState(r.lundiPentecoteTravaille);
  const [alsace, setAlsace] = useState(r.feriesAlsaceMoselle);
  const [facturation, setFacturation] = useState(r.nomFacturation);
  const [rangement, setRangement] = useState<string>(r.rangementAuto);
  const [ignorerAuto, setIgnorerAuto] = useState(r.ignorerReponsesAutomatiques);
  return (
    <PanneauFormulaire
      titre="Modifier le profil et le calendrier"
      fermer={props.fermer}
      apresEnregistrement={props.termine}
      enregistrer={() => props.pont.executer({
        type: "reglages.enregistrer",
        saisie: { nom, adresses: adresses.split(/[,;\s]+/).filter(Boolean), lundiPentecoteTravaille: pentecote, feriesAlsaceMoselle: alsace, nomFacturation: facturation, rangementAuto: rangement as Reglages["rangementAuto"], ignorerReponsesAutomatiques: ignorerAuto },
      })}
    >
      <ChampTexte id="profil-nom" champ="nom" libelle="Votre nom (signature des brouillons)" info="Étape 1 : sert à signer les brouillons de relance." valeur={nom} changer={setNom} />
      <ChampTexte id="profil-adresses" champ="adresses" libelle="Vos adresses d'expédition" info="Étape 1, la plus importante : toutes vos adresses professionnelles. Elles permettent de distinguer vos mails envoyés de vos mails reçus." valeur={adresses} changer={setAdresses}
        aide="Elles distinguent vos mails envoyés des mails reçus, et vos collègues des clients." />
      <ChampTexte id="profil-facturation" champ="nomFacturation" libelle="Collègue qui facture (prénom)" info="Quand un PV est signé, Cockpit vous rappelle de lui dire de facturer, et prépare le message. Laisser vide si vous facturez vous-même." valeur={facturation} changer={setFacturation} aide="Par exemple : Julie" />
      <ChampChoix id="profil-rangement" champ="rangementAuto" libelle="Rangement automatique des mails à l'import" valeur={rangement} changer={setRangement}
        info="Pour ne pas valider des milliers de mails un par un. « Sûrs » : le nom du projet est entre crochets dans l'objet (par exemple [ACF]), ou un ticket Jira dont le préfixe est connu. « Sûrs et probables » : s'y ajoutent les mails d'un fil déjà classé, d'une règle apprise, du domaine d'un client à un seul projet, ou dont l'objet nomme le projet ou son client. Les mails du mois et du mois dernier créent leurs tâches (demandes, questions) ; les archives plus anciennes sont rangées sans action. Tout s'annule en bloc."
        options={[
          { valeur: "probables", libelle: "Sûrs et probables (recommandé)" },
          { valeur: "surs", libelle: "Sûrs seulement : projet entre crochets" },
          { valeur: "aucun", libelle: "Aucun : tout valider à la main" },
        ]} />
      <CaseACocher id="profil-reponses-auto" libelle="Ignorer les réponses automatiques" aide="absence du bureau, accusé de réception" coche={ignorerAuto} changer={setIgnorerAuto} />
      <CaseACocher id="profil-pentecote" libelle="Lundi de Pentecôte travaillé" aide="journée de solidarité" coche={pentecote} changer={setPentecote} />
      <CaseACocher id="profil-alsace" libelle="Jours fériés d'Alsace-Moselle" aide="vendredi saint et 26 décembre" coche={alsace} changer={setAlsace} />
    </PanneauFormulaire>
  );
}
