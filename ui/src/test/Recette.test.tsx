import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { App } from "../App";
import { FournisseurNotifications } from "../composants/Notifications";
import { creerPontDemo } from "../demo/pontDemo";

function monter() {
  const u = userEvent.setup();
  render(<FournisseurNotifications><App pont={creerPontDemo()} /></FournisseurNotifications>);
  return u;
}

async function ouvrirLivraisons(u: ReturnType<typeof userEvent.setup>) {
  await screen.findByText("7 à faire");
  await u.click(screen.getByRole("button", { name: "Livraisons" }));
  return screen.findByRole("region", { name: /Livraisons à venir/ });
}

describe("Recette et livraisons (phase 2)", () => {
  it("montre la jauge de préparation de chaque livraison à venir", async () => {
    const u = monter();
    const vue = await ouvrirLivraisons(u);

    const gardp = within(vue).getByRole("group", { name: /Préparation de Livraison de la reprise des contrats/ });
    expect(gardp).toHaveTextContent("3 sur 5 tests OK · 1 KO");
    expect(gardp).toHaveTextContent("ne peut pas être prête : 1 test KO et 1 test non joué");
    expect(within(gardp).queryByRole("button", { name: "Déclarer prête" })).not.toBeInTheDocument();   // verrouillée
    expect(within(vue).getByRole("group", { name: /Préparation de MEP 2027-1/ })).toHaveTextContent("aucun test prévu");
  });

  it("refuse de forcer sans motif puis consigne le motif", async () => {
    const u = monter();
    const vue = await ouvrirLivraisons(u);
    const gardp = within(vue).getByRole("group", { name: /Préparation de Livraison de la reprise des contrats/ });

    await u.click(within(gardp).getByRole("button", { name: "Forcer…" }));
    await u.click(within(gardp).getByRole("button", { name: "Forcer avec ce motif" }));
    expect(await within(gardp).findByRole("alert")).toHaveTextContent("Indiquer le motif du forçage");

    await u.type(within(gardp).getByLabelText("Motif du forçage"), "accord du client pour livrer avec l'anomalie 4512");
    await u.click(within(gardp).getByRole("button", { name: "Forcer avec ce motif" }));

    await waitFor(() => expect(within(vue).getByRole("group", { name: /Préparation de Livraison de la reprise des contrats/ })).toHaveTextContent("Prête par forçage"));
    expect(within(vue).getByRole("group", { name: /Préparation de Livraison de la reprise des contrats/ })).toHaveTextContent("accord du client pour livrer avec l'anomalie 4512");
  });

  it("déclare prête, sans motif, une livraison sans test à valider", async () => {
    const u = monter();
    const vue = await ouvrirLivraisons(u);
    const mep = within(vue).getByRole("group", { name: /Préparation de MEP 2027-1/ });

    await u.click(within(mep).getByRole("button", { name: "Déclarer prête" }));

    expect(await screen.findByText(/« MEP 2027-1 » est prête/)).toBeInTheDocument();
  });

  it("fait vivre un test dans l'onglet Recette : KO, tâche de correction, revalidation", async () => {
    const u = monter();
    await u.click(within(await screen.findByRole("navigation", { name: "Projets" })).getByRole("button", { name: "GARDP, santé orange" }));
    await u.click(screen.getByRole("button", { name: "Ouvrir la fiche" }));
    await u.click(await screen.findByRole("tab", { name: "Recette" }));
    const panneau = within(screen.getByRole("tabpanel"));

    const prete = panneau.getByText("Contrôle des doublons").closest("li")!;
    expect(within(prete).queryByRole("button", { name: /passer à OK/ })).not.toBeInTheDocument();   // pas de raccourci : un test prêt se démarre d'abord
    await u.click(within(prete).getByRole("button", { name: /passer à En cours/ }));
    await u.click(within(panneau.getByText("Contrôle des doublons").closest("li")!).getByRole("button", { name: /passer à KO/ }));
    expect(await screen.findByText(/Une tâche de correction est créée/)).toBeInTheDocument();

    await u.click(within(screen.getByRole("tabpanel")).getByRole("button", { name: "KO (2)" }));
    const ko = within(screen.getByRole("tabpanel")).getByText("Contrôle des doublons").closest("li")!;
    expect(within(ko).getAllByRole("button").map((b) => b.getAttribute("aria-label")).filter(Boolean)).toContain("Contrôle des doublons : passer à Revalidation");
  });

  it("ajoute un test rattaché à une livraison depuis le formulaire", async () => {
    const u = monter();
    await u.click(within(await screen.findByRole("navigation", { name: "Projets" })).getByRole("button", { name: "GARDP, santé orange" }));
    await u.click(screen.getByRole("button", { name: "Ouvrir la fiche" }));
    await u.click(await screen.findByRole("tab", { name: "Recette" }));
    await u.click(screen.getByRole("button", { name: "Ajouter un test" }));
    const formulaire = await screen.findByRole("complementary", { name: "Ajouter un test de recette" });

    await u.click(within(formulaire).getByRole("button", { name: "Enregistrer" }));
    expect(await within(formulaire).findByText(/Le titre du test est vide/)).toBeInTheDocument();
    await u.type(within(formulaire).getByLabelText("Titre du test"), "Export des contrats expirés");
    await u.selectOptions(within(formulaire).getByLabelText("Livraison"), "Livraison de la reprise des contrats (lot 2)");
    await u.click(within(formulaire).getByRole("button", { name: "Enregistrer" }));

    expect(await screen.findByText("Test « Export des contrats expirés » ajouté.")).toBeInTheDocument();
    expect(within(screen.getByRole("tabpanel")).getByText("Export des contrats expirés")).toBeInTheDocument();
  });
});
