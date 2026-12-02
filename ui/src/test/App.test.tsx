import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { App } from "../App";
import { FournisseurNotifications } from "../composants/Notifications";
import { creerPontDemo } from "../demo/pontDemo";

function monter() {
  const utilisateur = userEvent.setup();
  render(
    <FournisseurNotifications>
      <App pont={creerPontDemo()} />
    </FournisseurNotifications>,
  );
  return utilisateur;
}

describe("Cockpit, aperçu avec les données de démonstration", () => {
  beforeEach(() => {
    document.documentElement.removeAttribute("data-theme");
    localStorage.clear();
  });

  it("ouvre sur Aujourd'hui et signale qu'il s'agit de données de démonstration", async () => {
    monter();
    expect(await screen.findByRole("heading", { level: 1, name: "Aujourd'hui" })).toBeInTheDocument();
    expect(screen.getByText("Mardi 01/12 · dernier import : hier 17 h")).toBeInTheDocument();
    expect(screen.getByRole("note")).toHaveTextContent("données fictives sur vos 7 clients AidPortfolio");
  });

  it("explique chaque couleur de santé, sans calcul caché", async () => {
    monter();
    const nav = await screen.findByRole("navigation", { name: "Projets" });
    const acf = within(nav).getByRole("button", { name: "ACF, santé rouge" });
    expect(acf).toHaveAttribute("title", expect.stringMatching(/^Rouge : tâche prioritaire en retard/));
    // GARDP est en build : aucune alerte budgétaire, même consommé au-delà du prévu.
    const rsf = within(nav).getByRole("button", { name: "RSF, santé orange" });
    expect(rsf).toHaveAttribute("title", "Orange : budget consommé à 90 % du prévu (27 j sur 30 j).");
  });

  it("met à jour le compteur dès qu'une action est cochée (bus d'événements)", async () => {
    const u = monter();
    expect(await screen.findByText("7 à faire")).toBeInTheDocument();
    await u.click(screen.getByLabelText("Chiffrer le lot d'évolutions 2027 (suivi des formations)"));
    expect(await screen.findByText("6 à faire")).toBeInTheDocument();
    expect(screen.getByLabelText("Chiffrer le lot d'évolutions 2027 (suivi des formations)")).toBeChecked();
  });

  it("filtre Aujourd'hui par projet depuis les tuiles", async () => {
    const u = monter();
    await u.click(await screen.findByRole("button", { name: /^IECD, santé orange, enveloppe/ }));
    expect(screen.getByText("Vue filtrée sur", { exact: false })).toHaveTextContent("IECD");
    const actions = screen.getByRole("region", { name: "Actions du jour" });
    expect(within(actions).getAllByRole("checkbox")).toHaveLength(1);
  });

  it("ouvre la palette avec Ctrl+K, filtre sans tenir compte des accents et ouvre la fiche du projet", async () => {
    const u = monter();
    await screen.findByText("7 à faire");
    await u.keyboard("{Control>}k{/Control}");
    const saisie = screen.getByRole("textbox", { name: "Rechercher une commande" });
    expect(saisie).toHaveFocus();
    await u.type(saisie, "europeen");
    expect(screen.getAllByRole("option")).toHaveLength(1);
    await u.keyboard("{Enter}");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(await screen.findByRole("heading", { level: 1, name: "IECD" })).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "Planning" })).toBeInTheDocument();
  });

  it("ferme le panneau avec Échap", async () => {
    const u = monter();
    const nav = await screen.findByRole("navigation", { name: "Projets" });
    await u.click(within(nav).getByRole("button", { name: /^RSF/ }));
    expect(screen.getByRole("complementary", { name: "Aperçu du projet RSF" })).toBeInTheDocument();
    await u.keyboard("{Escape}");
    expect(screen.queryByRole("complementary", { name: /Aperçu du projet/ })).not.toBeInTheDocument();
  });

  it("propose une commande vide claire quand rien ne correspond", async () => {
    const u = monter();
    await screen.findByText("7 à faire");
    await u.keyboard("{Control>}k{/Control}");
    await u.type(screen.getByRole("textbox", { name: "Rechercher une commande" }), "zzz");
    expect(await screen.findByText("Aucune commande ni aucun mail ne correspond. Essayez un nom de projet ou un mot du mail.")).toBeInTheDocument();
  });

  it("bascule le thème et pose l'attribut data-theme", async () => {
    const u = monter();
    await u.click(await screen.findByRole("button", { name: "Passer en mode sombre" }));
    expect(document.documentElement).toHaveAttribute("data-theme", "dark");
    await u.click(screen.getByRole("button", { name: "Passer en mode clair" }));
    expect(document.documentElement).toHaveAttribute("data-theme", "light");
  });

  it("reporte une relance en jours ouvrés, puis l'annule", async () => {
    const u = monter();
    const carte = await screen.findByRole("article", { name: "Relance Fondation Hans Wilsdorf" });
    await u.click(within(carte).getByRole("button", { name: "3 jours" }));
    // 01/12 + 3 jours ouvrés = vendredi 04/12
    expect(await screen.findByText("Relance reportée de 3 jours ouvrés, reprise le 04/12.")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("article", { name: "Relance Fondation Hans Wilsdorf" })).not.toBeInTheDocument());
    await u.click(screen.getByRole("button", { name: "Annuler" }));
    expect(await screen.findByRole("article", { name: "Relance Fondation Hans Wilsdorf" })).toBeInTheDocument();
  });

  it("n'affiche jamais plus de 5 relances, et détaille le score sur l'écran Relances", async () => {
    const u = monter();
    await screen.findByText("7 à faire");
    await u.click(screen.getByRole("button", { name: /^Relances/ }));
    const cartes = screen.getAllByRole("article");
    expect(cartes.length).toBeLessThanOrEqual(5);
    expect(cartes[0]).toHaveAccessibleName("Relance Action contre la Faim");
    expect(within(cartes[0]!).getByLabelText("Détail du score de priorité")).toHaveTextContent("32 / 40");
  });

  it("trie le tableau de bord du plus urgent au plus serein, et les budgets par écart", async () => {
    const u = monter();
    await screen.findByText("7 à faire");
    await u.click(screen.getByRole("button", { name: "Tableau de bord" }));
    const grille = screen.getByRole("region", { name: "8 projets, du plus urgent au plus serein" });
    const noms = within(grille).getAllByRole("button", { name: /Ouvrir l'aperçu$/ }).map((b) => b.textContent);
    expect(noms[0]).toMatch(/^ACF/);
    expect(noms[1]).toMatch(/^GARDP/);
    expect(noms[6]).toMatch(/^Agronutrition/);
    expect(noms[7]).toMatch(/^FAGI/);
    expect(within(grille).getAllByText("AMS · PIFI")).toHaveLength(1); // ACF seul : les autres clients n'ont pas de modules

    const budgets = screen.getByRole("table");
    const premiereLigne = within(budgets).getAllByRole("row")[1]!;
    expect(premiereLigne).toHaveTextContent("RSF");
    expect(premiereLigne).toHaveTextContent("+3 j (+10 %)");
    // Les projets en build (GARDP, FHW, Agronutrition) n'ont pas d'enveloppe à suivre.
    expect(within(budgets).queryByText("GARDP")).not.toBeInTheDocument();
    expect(within(budgets).getAllByRole("row")).toHaveLength(6); // en-tête + 5 projets en run
  });

  it("indique les écrans prévus plus tard sans faux contenu", async () => {
    const u = monter();
    await screen.findByText("7 à faire");
    await u.click(screen.getByRole("button", { name: "Réunion" }));
    expect(screen.getByRole("heading", { name: "Réunion du lundi : prévu en phase 2" })).toBeInTheDocument();
  });
});

describe("Chargement", () => {
  it("affiche un squelette seulement si l'attente dépasse 200 ms", async () => {
    vi.useFakeTimers();
    render(
      <FournisseurNotifications>
        <App pont={creerPontDemo({ delaiMs: 1000 })} />
      </FournisseurNotifications>,
    );
    expect(screen.queryByRole("status", { name: "Chargement en cours" })).not.toBeInTheDocument();
    await act(async () => void vi.advanceTimersByTime(250));
    expect(screen.getByRole("status", { name: "Chargement en cours" })).toBeInTheDocument();
    await act(async () => void vi.advanceTimersByTime(1000));
    expect(screen.queryByRole("status", { name: "Chargement en cours" })).not.toBeInTheDocument();
    vi.useRealTimers();
  });
});
