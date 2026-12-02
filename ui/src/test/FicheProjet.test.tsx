import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { App } from "../App";
import { FournisseurNotifications } from "../composants/Notifications";
import { creerPontDemo } from "../demo/pontDemo";

async function ouvrirFiche(nom = "Agronutrition") {
  const u = userEvent.setup();
  render(
    <FournisseurNotifications>
      <App pont={creerPontDemo()} />
    </FournisseurNotifications>,
  );
  const nav = await screen.findByRole("navigation", { name: "Projets" });
  await u.click(within(nav).getByRole("button", { name: new RegExp(`^${nom}`) }));
  await u.click(screen.getByRole("button", { name: "Ouvrir la fiche" }));
  await screen.findByRole("tablist", { name: "Sections de la fiche" });
  return u;
}

describe("Fiche projet", () => {
  it("affiche l'en-tête et les onglets, navigables aux flèches", async () => {
    const u = await ouvrirFiche();

    expect(screen.getByRole("heading", { level: 1, name: "Agronutrition" })).toBeInTheDocument();
    expect(screen.getByText("Build · actif")).toBeInTheDocument();
    screen.getByRole("tab", { name: "Vue d'ensemble" }).focus();
    await u.keyboard("{ArrowRight}");
    expect(screen.getByRole("tab", { name: "Planning" })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByRole("tab", { name: "Planning" })).toHaveFocus();
  });

  it("propose de ramener un jalon posé un jour férié au jour ouvré précédent", async () => {
    const u = await ouvrirFiche();
    await u.click(screen.getByRole("tab", { name: "Planning" }));
    await u.click(screen.getAllByRole("button", { name: "Ajouter un jalon" })[0]!);

    const panneau = screen.getByRole("complementary", { name: "Ajouter un jalon" });
    await u.type(within(panneau).getByLabelText("Libellé"), "Mise en production lot 12");
    const date = within(panneau).getByLabelText("Date");
    await u.clear(date);
    await u.type(date, "2026-12-25");
    await u.click(within(panneau).getByRole("button", { name: "Enregistrer" }));

    expect(await within(panneau).findByText("Le vendredi 25/12 n'est pas un jour ouvré (jour férié : Noël). Ramener l'échéance au jeudi 24/12 ?")).toBeInTheDocument();
    await u.click(within(panneau).getByRole("button", { name: "Ramener au 24/12" }));

    expect(await screen.findByText("Jalon « Mise en production lot 12 » enregistré au jeudi 24/12.")).toBeInTheDocument();
    expect(screen.queryByRole("complementary", { name: "Ajouter un jalon" })).not.toBeInTheDocument();
    expect(await screen.findByText("Mise en production lot 12")).toBeInTheDocument();
  });

  it("affiche l'erreur sous le champ concerné et l'efface à la correction", async () => {
    const u = await ouvrirFiche("RSF");
    await u.click(screen.getByRole("tab", { name: "Enveloppe" }));
    await u.click(screen.getByRole("button", { name: "Ajouter un lot" }));
    const panneau = screen.getByRole("complementary", { name: "Ajouter un lot d'évolutions" });

    await u.click(within(panneau).getByRole("button", { name: "Enregistrer" }));

    const libelle = within(panneau).getByLabelText("Libellé");
    expect(await within(panneau).findByText(/Le libellé est vide/)).toBeInTheDocument();
    expect(libelle).toHaveAttribute("aria-invalid", "true");
    await u.type(libelle, "L");
    expect(libelle).toHaveAttribute("aria-invalid", "false");
  });

  it("ajoute un lot d'évolutions et ne le compte dans l'enveloppe qu'une fois le devis signé", async () => {
    const u = await ouvrirFiche("RSF");
    await u.click(screen.getByRole("tab", { name: "Enveloppe" }));
    expect(screen.getByText("27 j consommés sur 30 j")).toBeInTheDocument();
    await u.click(screen.getByRole("button", { name: "Ajouter un lot" }));
    const panneau = screen.getByRole("complementary", { name: "Ajouter un lot d'évolutions" });

    await u.type(within(panneau).getByLabelText("Libellé"), "Lot d'évolutions 12");
    expect(within(panneau).getByLabelText("Étape")).toHaveDisplayValue("Souhaits regroupés");
    for (const [champ, valeur] of [["Prévu (chiffrage)", "15"], ["Consommé", "9"], ["Reste à faire", "4,5"]] as const) {
      const entree = within(panneau).getByLabelText(champ);
      await u.clear(entree);
      await u.type(entree, valeur);
    }
    await u.click(within(panneau).getByRole("button", { name: "Enregistrer" }));

    expect(await screen.findByText("« Lot d'évolutions 12 » enregistré : 9 j consommés sur 15 j.")).toBeInTheDocument();
    const ligne = (await screen.findByRole("cell", { name: "Lot d'évolutions 12" })).closest("tr")!;
    expect(ligne).toHaveTextContent("Souhaits regroupés");
    expect(ligne).toHaveTextContent("4.5");
    expect(screen.getByText("27 j consommés sur 30 j")).toBeInTheDocument();   // pas encore signé : l'enveloppe ne bouge pas

    await u.click(within(ligne).getByRole("button", { name: "Modifier Lot d'évolutions 12" }));
    const edition = screen.getByRole("complementary", { name: /Modifier « Lot d'évolutions 12 »/ });
    await u.selectOptions(within(edition).getByLabelText("Étape"), "Devis signé");
    await u.click(within(edition).getByRole("button", { name: "Enregistrer" }));

    expect(await screen.findByText("36 j consommés sur 45 j")).toBeInTheDocument();
  });

  it("montre l'étape d'un lot et le nombre de tickets ouverts de son étiquette Jira", async () => {
    const u = await ouvrirFiche("RSF");
    await u.click(screen.getByRole("tab", { name: "Enveloppe" }));

    const ligne = screen.getByRole("cell", { name: /Lot d'évolutions 2027-1/ }).closest("tr")!;
    expect(ligne).toHaveTextContent("Estimation à valider par le client");
    expect(ligne).toHaveTextContent("5 tickets ouverts");

    await u.click(within(ligne).getByRole("button", { name: "Modifier Lot d'évolutions 2027-1" }));
    expect(within(screen.getByRole("complementary", { name: /Modifier « Lot d'évolutions 2027-1 »/ })).getByLabelText("Étiquette Jira du lot")).toHaveValue("RSF_2027-1");
  });

  it("n'affiche aucune enveloppe pour un projet en build", async () => {
    await ouvrirFiche("Agronutrition");

    expect(screen.queryByRole("tab", { name: "Enveloppe" })).not.toBeInTheDocument();
    expect(screen.queryByText(/Enveloppe ·/)).not.toBeInTheDocument();
  });

  it("crée une tâche en saisie rapide puis la coche", async () => {
    const u = await ouvrirFiche();
    await u.click(screen.getByRole("tab", { name: "To-dos" }));

    await u.type(screen.getByLabelText("Nouvelle tâche"), "Relire le cadrage v2{Enter}");

    expect(await screen.findByText("Tâche « Relire le cadrage v2 » créée.")).toBeInTheDocument();
    const caseTache = await screen.findByRole("checkbox", { name: /Relire le cadrage v2/ });
    await u.click(caseTache);
    await waitFor(() => expect(screen.getByRole("checkbox", { name: /Relire le cadrage v2/ })).toBeChecked());
  });

  it("supprime un jalon avec une notification annulable", async () => {
    const u = await ouvrirFiche();
    await u.click(screen.getByRole("tab", { name: "Planning" }));
    await u.click(screen.getByRole("button", { name: "Modifier Atelier de cadrage du suivi des essais" }));

    await u.click(within(screen.getByRole("complementary", { name: "Modifier le jalon" })).getByRole("button", { name: "Supprimer" }));

    expect(await screen.findByText("« Atelier de cadrage du suivi des essais » supprimé.")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("button", { name: "Modifier Atelier de cadrage du suivi des essais" })).not.toBeInTheDocument());
    await u.click(screen.getByRole("button", { name: "Annuler" }));
    expect(await screen.findByRole("button", { name: "Modifier Atelier de cadrage du suivi des essais" })).toBeInTheDocument();
  });

  it("crée un projet depuis le tableau de bord et ouvre sa fiche", async () => {
    const u = userEvent.setup();
    render(
      <FournisseurNotifications>
        <App pont={creerPontDemo()} />
      </FournisseurNotifications>,
    );
    await screen.findByText("7 à faire");
    await u.click(screen.getByRole("button", { name: "Tableau de bord" }));
    await u.click(within(screen.getByRole("main")).getByRole("button", { name: "Créer un projet" }));

    const panneau = await screen.findByRole("complementary", { name: "Créer un projet" });
    expect(within(panneau).getByRole("option", { name: "Kanban (disponible en phase 2)" })).toBeDisabled();
    await u.type(within(panneau).getByLabelText("Nom du projet"), "RSF – Impact");
    await u.selectOptions(within(panneau).getByLabelText("Client"), "Reporters sans frontières");
    await u.selectOptions(within(panneau).getByLabelText("Mode"), "Run (support et évolutions)");
    await u.type(within(panneau).getByLabelText("Modules"), "AMS, PIFI");
    await u.click(within(panneau).getByRole("button", { name: "Créer le projet" }));

    expect(await screen.findByRole("heading", { level: 1, name: "RSF – Impact" })).toBeInTheDocument();
    expect(screen.getByText("Run · AMS · PIFI · actif")).toBeInTheDocument();
    expect(screen.getByText("Poser un premier jalon")).toBeInTheDocument();
    expect(within(screen.getByRole("navigation", { name: "Projets" })).getByRole("button", { name: /^RSF – Impact/ })).toBeInTheDocument();
  });

  it("filtre le planning d'ACF par module, en gardant ce qui concerne tout le projet", async () => {
    const u = await ouvrirFiche("ACF");
    await u.click(screen.getByRole("tab", { name: "Planning" }));
    expect(screen.getByRole("button", { name: "Modifier Recette du lot d'évolutions AMS 2026-2" })).toBeInTheDocument();

    await u.click(within(screen.getByRole("group", { name: "Filtrer par module" })).getByRole("button", { name: "PIFI" }));

    expect(screen.queryByRole("button", { name: "Modifier Recette du lot d'évolutions AMS 2026-2" })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Modifier MEP PIFI – lot 2026-2" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Modifier COPIL trimestriel" })).toBeInTheDocument();

    await u.click(screen.getAllByRole("button", { name: "Ajouter un jalon" })[0]!);
    expect(within(screen.getByRole("complementary", { name: "Ajouter un jalon" })).getByLabelText("Module")).toHaveDisplayValue("PIFI");
  });
});

describe("Devis et avenants", () => {
  it("distingue un devis d'un avenant et précise s'il compte dans le budget", async () => {
    const u = await ouvrirFiche("IECD");
    await u.click(screen.getByRole("tab", { name: "Enveloppe" }));
    expect(screen.getByText("Devis · 6 j · non signé")).toBeInTheDocument();

    await u.click(screen.getByRole("button", { name: "Ajouter un devis ou un avenant" }));
    const panneau = screen.getByRole("complementary", { name: "Ajouter un devis ou un avenant" });
    expect(within(panneau).getByLabelText("Nature")).toHaveDisplayValue("Devis");
    await u.selectOptions(within(panneau).getByLabelText("Nature"), "Avenant");
    await u.type(within(panneau).getByLabelText("Libellé"), "Formation complémentaire");
    const jours = within(panneau).getByLabelText("Jours");
    await u.clear(jours);
    await u.type(jours, "3");
    await u.click(within(panneau).getByLabelText("Signé par le client"));
    await u.click(within(panneau).getByRole("button", { name: "Enregistrer" }));

    expect(await screen.findByText("Avenant « Formation complémentaire » (3 j) enregistré, compté dans le budget prévu.")).toBeInTheDocument();
    expect(screen.getByText("Avenant · 3 j · signé")).toBeInTheDocument();
  });

  it("appelle une livraison une MEP", async () => {
    const u = await ouvrirFiche("GARDP");
    await u.click(screen.getByRole("tab", { name: "Planning" }));

    expect(screen.getByRole("heading", { name: "Jalons et MEP" })).toBeInTheDocument();
    expect(screen.getAllByText("MEP").length).toBeGreaterThan(0);
  });
});
