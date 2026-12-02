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

describe("Livraisons, PV et facturation", () => {
  it("rappelle à Aujourd'hui les PV à émettre et la facturation à demander, le plus ancien d'abord", async () => {
    monter();
    const section = await screen.findByRole("region", { name: /Livraisons et facturation/ });

    const lignes = within(section).getAllByRole("listitem");
    expect(lignes).toHaveLength(2);
    expect(lignes[0]).toHaveTextContent("ACF");
    expect(lignes[0]).toHaveTextContent("PV de recette à émettre pour « Livraison en recette du lot AMS 2026-1 »");   // livré le 26/11, le plus ancien
    expect(lignes[1]).toHaveTextContent("RSF");
    expect(lignes[1]).toHaveTextContent("PV de MEP signé le 27/11 : dire à Julie de facturer « MEP 2026-3 »");
  });

  it("suit le circuit : PV envoyé, PV signé, puis facturation demandée avec le message prêt à copier pour Julie", async () => {
    const u = monter();
    const section = await screen.findByRole("region", { name: /Livraisons et facturation/ });
    const acf = within(section).getAllByRole("listitem")[0]!;

    await u.click(within(acf).getByRole("button", { name: "PV envoyé au client" }));
    expect(await screen.findByText(/une attente de signature est ouverte/)).toBeInTheDocument();
    await waitFor(() => expect(within(screen.getByRole("region", { name: /Livraisons et facturation/ })).getAllByRole("listitem")).toHaveLength(1));

    // la livraison suivante, déjà signée : on prévient Julie
    const rsf = within(screen.getByRole("region", { name: /Livraisons et facturation/ })).getAllByRole("listitem")[0]!;
    expect(within(rsf).getByRole("button", { name: "Copier le message" })).toBeInTheDocument();
    await u.click(within(rsf).getByRole("button", { name: "Facturation demandée" }));
    expect(await screen.findByText(/Facturation demandée à Julie/)).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("region", { name: /Livraisons et facturation/ })).not.toBeInTheDocument());
  });

  it("montre dans la fiche projet l'état du PV et propose les étapes, sans rien proposer pour un simple jalon", async () => {
    const u = monter();
    await u.click(await screen.findByRole("button", { name: "RSF, santé orange" }));
    await u.click(screen.getByRole("button", { name: "Ouvrir la fiche" }));
    await u.click(await screen.findByRole("tab", { name: "Planning" }));

    const planning = within(screen.getByRole("tabpanel"));
    const mep = planning.getByText("MEP 2026-3").closest("li")!;
    expect(mep).toHaveTextContent("PV de MEP : facturation à demander · signé le 27/11 (PV-2026-027)");
    expect(within(mep).getByRole("button", { name: "Facturation demandée" })).toBeInTheDocument();
    const copil = planning.getByText("COPIL semestriel").closest("li")!;
    expect(copil).not.toHaveTextContent("PV");
  });

  it("n'affiche les réglages de PV dans le formulaire que pour une livraison, et liste les devis du projet", async () => {
    const u = monter();
    await u.click(await screen.findByRole("button", { name: "IECD, santé orange" }));
    await u.click(screen.getByRole("button", { name: "Ouvrir la fiche" }));
    await u.click(await screen.findByRole("tab", { name: "Planning" }));
    await u.click(screen.getAllByRole("button", { name: "Ajouter un jalon" })[0]!);
    const panneau = await screen.findByRole("complementary", { name: "Ajouter un jalon" });

    expect(within(panneau).queryByLabelText("PV attendu")).not.toBeInTheDocument();
    await u.type(within(panneau).getByLabelText("Libellé"), "Livraison lot 2027-1");

    expect(within(panneau).getByLabelText("PV attendu")).toHaveDisplayValue("Automatique (PV de recette)");
    expect(within(panneau).getByRole("option", { name: "D-2026-041 · Évolutions 2027 – suivi des formations" })).toBeInTheDocument();
    expect(within(panneau).getByLabelText(/Livraison facturable/)).toBeChecked();
  });

  it("demande le prénom de la collègue qui facture dans le profil", async () => {
    const u = monter();
    await u.click(await screen.findByRole("button", { name: "Réglages" }));
    await u.click(screen.getAllByRole("button", { name: /Modifier/ })[0]!);

    const panneau = await screen.findByRole("complementary", { name: /profil/i });
    expect(within(panneau).getByLabelText("Collègue qui facture (prénom)")).toHaveValue("Julie");
  });
});
