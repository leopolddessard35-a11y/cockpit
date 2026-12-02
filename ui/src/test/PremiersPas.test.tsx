import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { App } from "../App";
import { FournisseurNotifications } from "../composants/Notifications";
import { creerPontDemo } from "../demo/pontDemo";
import type { Instantane, Pont, Referentiel } from "../pont/contrat";

/** Pont de démonstration vidé : aucun projet, et le nombre de clients voulu. */
function pontVide(clients: number): Pont {
  const base = creerPontDemo();
  return {
    ...base,
    instantane: async (): Promise<Instantane> => ({ ...(await base.instantane()), projets: [], actions: [], echeances: [], jalons: [], relances: [] }),
    referentiel: async (): Promise<Referentiel> => {
      const r = await base.referentiel();
      return { ...r, clients: r.clients.slice(0, clients) };
    },
  };
}

function monter(pont: Pont) {
  const u = userEvent.setup();
  render(<FournisseurNotifications><App pont={pont} /></FournisseurNotifications>);
  return u;
}

describe("Premiers pas", () => {
  it("guide vers un premier client quand rien n'existe, et empêche de créer un projet sans client", async () => {
    monter(pontVide(0));

    expect(await screen.findByRole("heading", { name: "Bienvenue dans Cockpit" })).toBeInTheDocument();
    expect(screen.getByText(/Il faut d'abord au moins un client/)).toBeInTheDocument();
    expect(screen.getByRole("list").querySelectorAll("li")).toHaveLength(4);   // adresses, clients, projet, import : dans cet ordre
    expect(within(screen.getByRole("region", { name: "Bienvenue dans Cockpit" })).getByRole("button", { name: "Créer un projet" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Ajouter un client" })).toBeEnabled();
  });

  it("propose de créer le projet dès qu'un client existe, et l'ouvre", async () => {
    const u = monter(pontVide(1));
    const guide = await screen.findByRole("region", { name: "Bienvenue dans Cockpit" });

    await u.click(within(guide).getByRole("button", { name: "Créer un projet" }));

    expect(await screen.findByRole("complementary", { name: "Créer un projet" })).toBeInTheDocument();
  });

  it("garde un bouton « + Projet » toujours visible dans la barre latérale", async () => {
    const u = monter(pontVide(1));
    const nav = await screen.findByRole("complementary", { name: "Navigation principale" }).catch(() => screen.getByLabelText("Navigation principale"));

    await u.click(within(nav).getByRole("button", { name: "Créer un projet" }));

    expect(await screen.findByRole("complementary", { name: "Créer un projet" })).toBeInTheDocument();
  });
});

describe("Infobulles d'aide", () => {
  it("explique les champs du projet, y compris les seuils de santé, avec une aide accessible au clavier", async () => {
    const u = monter(pontVide(1));
    await u.click(within(await screen.findByRole("region", { name: "Bienvenue dans Cockpit" })).getByRole("button", { name: "Créer un projet" }));
    const panneau = await screen.findByRole("complementary", { name: "Créer un projet" });

    const aides = within(panneau).getAllByRole("button", { name: "Aide" });
    expect(aides.length).toBeGreaterThanOrEqual(8);
    const bulles = within(panneau).getAllByRole("tooltip", { hidden: true }).map((b) => b.textContent ?? "");
    expect(bulles.some((t) => t.includes("passe à l'orange"))).toBe(true);
    expect(bulles.some((t) => t.includes("Build : estimé et vendu tel quel"))).toBe(true);
    // Chaque bouton « ? » est relié à son texte pour les lecteurs d'écran.
    aides.forEach((a) => expect(document.getElementById(a.getAttribute("aria-describedby")!)).toHaveAttribute("role", "tooltip"));
  });

  it("guide l'ordre des premières étapes depuis la barre latérale", async () => {
    monter(pontVide(1));
    const nav = await screen.findByLabelText("Navigation principale");

    expect(within(nav).getAllByRole("tooltip", { hidden: true })[0]).toHaveTextContent("1. vos adresses");
  });
});
