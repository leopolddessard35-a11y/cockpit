import { useState } from "react";
import type {
  AvenantFiche, ClientFiche, FicheProjet, JalonFiche, Lot, Methode, Pont, Priorite, ResultatSaisie, StatutProjet, TacheFiche,
} from "../pont/contrat";
import { CaseACocher, ChampChoix, ChampTexte, PanneauFormulaire, lireNombre } from "./Formulaire";

interface Commun {
  pont: Pont;
  fermer: () => void;
  /** Après un enregistrement réussi : message à afficher et identifiant créé ou modifié. */
  termine: (resultat: ResultatSaisie) => void;
  supprimer?: () => void;
}

const nombreOuZero = (v: string) => (Number.isNaN(lireNombre(v)) ? 0 : lireNombre(v));
const texte = (n: number) => String(n).replace(".", ",");

/** Création ou modification d'un projet : client, méthode, budget, seuils de santé, mots-clés, lien Claude. */
export function FormulaireProjet(props: Commun & { projet: FicheProjet | null; clients: ClientFiche[]; methodes: Methode[] }) {
  const p = props.projet;
  const [nom, setNom] = useState(p?.nom ?? "");
  const [clientId, setClientId] = useState(p?.clientId ?? props.clients[0]?.id ?? "");
  const [methode, setMethode] = useState(p?.methode ?? "Libre");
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
        },
      })}
    >
      <ChampTexte id="projet-nom" champ="nom" libelle="Nom du projet" valeur={nom} changer={setNom} requis />
      {props.clients.length === 0 ? (
        <p className="t4">Aucun client n'est encore saisi. Créer d'abord le client dans Réglages, Clients.</p>
      ) : (
        <ChampChoix id="projet-client" champ="clientId" libelle="Client" valeur={clientId} changer={setClientId}
          options={props.clients.map((c) => ({ valeur: c.id, libelle: c.nom }))} />
      )}
      <div className="duo">
        <ChampChoix id="projet-methode" champ="methode" libelle="Méthode" valeur={methode} changer={setMethode}
          aide="Libre : jalons et tâches, sans structure imposée."
          options={props.methodes.map((m) => ({ valeur: m.nom, libelle: m.disponible ? m.nom : `${m.nom} (${m.precision.toLowerCase()})`, desactivee: !m.disponible }))} />
        <ChampChoix id="projet-statut" champ="statut" libelle="Statut" valeur={statut} changer={(v) => setStatut(v as StatutProjet)}
          options={[{ valeur: "actif", libelle: "Actif" }, { valeur: "termine", libelle: "Terminé" }, { valeur: "archive", libelle: "Archivé" }]} />
      </div>
      <ChampTexte id="projet-budget" champ="budgetInitial" libelle="Budget initial (jours)" valeur={budget} changer={setBudget}
        aide="En run, laisser 0 : le prévu est alors la somme des lots d'évolutions." />
      <ChampTexte id="projet-mots" champ="motsCles" libelle="Mots-clés pour reconnaître ce projet à l'import" valeur={motsCles} changer={setMotsCles}
        aide="Séparés par des virgules, par exemple : DC-07, facturation" />
      <ChampTexte id="projet-lien" champ="lienClaude" libelle="Lien vers le projet Claude (facultatif)" type="url" valeur={lien} changer={setLien} />
      <fieldset className="formulaire" style={{ border: 0, padding: 0, margin: 0 }}>
        <legend className="t4" style={{ marginBottom: 8 }}>Seuils de santé</legend>
        <div className="trio">
          <ChampTexte id="projet-alerte" champ="seuilAlerte" libelle="Orange au-delà de (%)" valeur={alerte} changer={setAlerte} />
          <ChampTexte id="projet-critique" champ="seuilCritique" libelle="Rouge au-delà de (%)" valeur={critique} changer={setCritique} />
          <ChampTexte id="projet-proche" champ="joursEcheanceProche" libelle="Échéance proche (jours ouvrés)" valeur={proche} changer={setProche} />
        </div>
        <CaseACocher id="projet-retard" libelle="Compter les tâches en retard" aide="orange, rouge si prioritaire" coche={retard} changer={setRetard} />
      </fieldset>
    </PanneauFormulaire>
  );
}

export function FormulaireJalon(props: Commun & { projetId: string; jalon: JalonFiche | null; aujourdhui: string }) {
  const j = props.jalon;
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
          saisie: { id: j?.id ?? null, projetId: props.projetId, libelle, date: proposee ?? date, type, atteint, confirmerJourNonOuvre: confirmer },
        });
      }}
    >
      <ChampTexte id="jalon-libelle" champ="libelle" libelle="Libellé" valeur={libelle} changer={setLibelle} aide="Par exemple : Comité de pilotage, Mise en production lot 12" />
      <div className="duo">
        <ChampTexte id="jalon-date" champ="date" libelle="Date" type="date" valeur={date} changer={setDate} />
        <ChampChoix id="jalon-type" champ="type" libelle="Type" valeur={type} changer={(v) => setType(v as "jalon" | "livraison")}
          options={[{ valeur: "jalon", libelle: "Jalon" }, { valeur: "livraison", libelle: "Livraison" }]} />
      </div>
      {j && <CaseACocher id="jalon-atteint" libelle="Jalon atteint" coche={atteint} changer={setAtteint} />}
    </PanneauFormulaire>
  );
}

export function FormulaireLot(props: Commun & { projetId: string; lot: Lot | null }) {
  const l = props.lot;
  const [libelle, setLibelle] = useState(l?.libelle ?? "");
  const [prevu, setPrevu] = useState(texte(l?.prevu ?? 0));
  const [consomme, setConsomme] = useState(texte(l?.consomme ?? 0));
  const [reste, setReste] = useState(texte(l?.resteAFaire ?? 0));
  return (
    <PanneauFormulaire
      titre={l ? `Modifier « ${l.libelle} »` : "Ajouter un lot ou une ligne budgétaire"}
      sousTitre="En jours. En run, un lot d'évolutions par ligne ; le support n'est pas budgété."
      fermer={props.fermer}
      supprimer={props.supprimer}
      apresEnregistrement={props.termine}
      enregistrer={() => props.pont.executer({
        type: "lot.enregistrer",
        saisie: { id: l?.id ?? null, projetId: props.projetId, libelle, prevu: nombreOuZero(prevu), consomme: nombreOuZero(consomme), resteAFaire: nombreOuZero(reste) },
      })}
    >
      <ChampTexte id="lot-libelle" champ="libelle" libelle="Libellé" valeur={libelle} changer={setLibelle} aide="Par exemple : Lot d'évolutions 12" />
      <div className="trio">
        <ChampTexte id="lot-prevu" champ="prevu" libelle="Prévu (chiffrage)" valeur={prevu} changer={setPrevu} />
        <ChampTexte id="lot-consomme" champ="consomme" libelle="Consommé" valeur={consomme} changer={setConsomme} />
        <ChampTexte id="lot-reste" champ="resteAFaire" libelle="Reste à faire" valeur={reste} changer={setReste} />
      </div>
    </PanneauFormulaire>
  );
}

export function FormulaireAvenant(props: Commun & { projetId: string; avenant: AvenantFiche | null }) {
  const a = props.avenant;
  const [libelle, setLibelle] = useState(a?.libelle ?? "");
  const [jours, setJours] = useState(texte(a?.jours ?? 0));
  const [signe, setSigne] = useState(a?.signe ?? false);
  return (
    <PanneauFormulaire
      titre={a ? "Modifier l'avenant" : "Ajouter un avenant"}
      sousTitre="Seuls les avenants signés s'ajoutent au budget prévu."
      fermer={props.fermer}
      supprimer={props.supprimer}
      apresEnregistrement={props.termine}
      enregistrer={() => props.pont.executer({ type: "avenant.enregistrer", saisie: { id: a?.id ?? null, projetId: props.projetId, libelle, jours: nombreOuZero(jours), signe } })}
    >
      <ChampTexte id="avenant-libelle" champ="libelle" libelle="Libellé" valeur={libelle} changer={setLibelle} />
      <ChampTexte id="avenant-jours" champ="jours" libelle="Jours" valeur={jours} changer={setJours} />
      <CaseACocher id="avenant-signe" libelle="Avenant signé" coche={signe} changer={setSigne} />
    </PanneauFormulaire>
  );
}

export function FormulaireTache(props: Commun & { projetId: string | null; tache: TacheFiche | null }) {
  const t = props.tache;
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
          saisie: { id: t?.id ?? null, projetId: props.projetId, titre, echeance: (date ?? echeance) || null, priorite, faite, confirmerJourNonOuvre: confirmer },
        });
      }}
    >
      <ChampTexte id="tache-titre" champ="titre" libelle="Titre" valeur={titre} changer={setTitre} />
      <div className="duo">
        <ChampTexte id="tache-echeance" champ="echeance" libelle="Échéance (facultative)" type="date" valeur={echeance} changer={setEcheance} />
        <ChampChoix id="tache-priorite" champ="priorite" libelle="Priorité" valeur={priorite} changer={(v) => setPriorite(v as Priorite)}
          options={[{ valeur: "haute", libelle: "Haute" }, { valeur: "normale", libelle: "Normale" }, { valeur: "basse", libelle: "Basse" }]} />
      </div>
      {t && <CaseACocher id="tache-faite" libelle="Tâche faite" coche={faite} changer={setFaite} />}
    </PanneauFormulaire>
  );
}
