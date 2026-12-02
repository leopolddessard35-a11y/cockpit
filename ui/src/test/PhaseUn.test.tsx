import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { App } from "../App";
import { FournisseurNotifications } from "../composants/Notifications";
import { Verrouillage } from "../composants/Verrouillage";
import { creerPontDemo } from "../demo/pontDemo";

async function ouvrir(pont = creerPontDemo()) {
  const u = userEvent.setup();
  render(<FournisseurNotifications><App pont={pont} /></FournisseurNotifications>);
  await screen.findByText("7 à faire");
  return { u, pont };
}

describe("Saisie rapide", () => {
  it("s'ouvre avec Ctrl+Alt+N, enregistre une tâche sans projet avec Entrée et se ferme", async () => {
    const { u, pont } = await ouvrir();
    const executer = vi.spyOn(pont, "executer");

    await u.keyboard("{Control>}{Alt>}n{/Alt}{/Control}");
    const champ = await screen.findByLabelText("Nouvelle tâche, sans projet");
    expect(champ).toHaveFocus();
    await u.type(champ, "Rappeler le client{Enter}");

    await waitFor(() => expect(executer).toHaveBeenCalled());
    const commande = executer.mock.calls[0]![0] as { type: string; saisie: { projetId: string | null; titre: string } };
    expect(commande.type).toBe("tache.enregistrer");
    expect(commande.saisie).toMatchObject({ projetId: null, titre: "Rappeler le client" });
    await waitFor(() => expect(screen.queryByRole("dialog", { name: "Saisie rapide d'une tâche" })).not.toBeInTheDocument());
  });

  it("refuse une tâche vide avec un message clair", async () => {
    const { u } = await ouvrir();
    await u.keyboard("{Control>}{Alt>}n{/Alt}{/Control}");
    await u.keyboard("{Enter}");

    expect(await screen.findByRole("alert")).toHaveTextContent("Écrire la tâche à retenir");
    await u.keyboard("{Escape}");
    expect(screen.queryByRole("dialog", { name: "Saisie rapide d'une tâche" })).not.toBeInTheDocument();
  });
});

describe("Sauvegardes", () => {
  it("liste les sauvegardes, demande confirmation, puis programme la restauration", async () => {
    const { u, pont } = await ouvrir();
    const restaurer = vi.spyOn(pont, "restaurerSauvegarde");
    await u.click(screen.getByRole("button", { name: /Réglages/ }));
    await u.click(await screen.findByRole("tab", { name: "Sauvegardes" }));
    expect(await screen.findByText("Sauvegarde du 02/12/2026 à 09:05")).toBeInTheDocument();

    await u.click(screen.getAllByRole("button", { name: "Restaurer…" })[0]!);
    expect(restaurer).not.toHaveBeenCalled();   // rien tant que la confirmation n'est pas donnée
    await u.click(screen.getByRole("button", { name: "Confirmer la restauration" }));

    await waitFor(() => expect(restaurer).toHaveBeenCalledWith("20261202-0905"));
    expect(await screen.findByText(/Dans l'application, la restauration est faite à la prochaine ouverture/)).toBeInTheDocument();
  });
});

describe("Verrouillage après inactivité", () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it("couvre l'écran après le délai, puis se lève d'un clic ; l'activité repousse le délai", () => {
    render(<Verrouillage delaiMs={1000} />);
    act(() => { vi.advanceTimersByTime(800); });
    act(() => { window.dispatchEvent(new Event("mousemove")); });
    act(() => { vi.advanceTimersByTime(800); });
    expect(screen.queryByRole("dialog", { name: "Cockpit verrouillé" })).not.toBeInTheDocument();

    act(() => { vi.advanceTimersByTime(300); });
    const verrou = screen.getByRole("dialog", { name: "Cockpit verrouillé" });
    expect(within(verrou).getByRole("button", { name: "Déverrouiller" })).toHaveFocus();

    act(() => { within(verrou).getByRole("button", { name: "Déverrouiller" }).click(); });
    expect(screen.queryByRole("dialog", { name: "Cockpit verrouillé" })).not.toBeInTheDocument();
  });
});
