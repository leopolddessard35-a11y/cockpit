import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { App } from "../App";
import { FournisseurNotifications } from "../composants/Notifications";
import { creerPontDemo } from "../demo/pontDemo";

async function ouvrir() {
  const u = userEvent.setup();
  const pont = creerPontDemo();
  render(<FournisseurNotifications><App pont={pont} /></FournisseurNotifications>);
  await screen.findByText("7 à faire");
  return { u, pont };
}

describe("Branchement Outlook et synchronisation", () => {
  it("n'offre plus l'import de mails à la main, mais « Synchroniser maintenant » dans la boîte d'entrée", async () => {
    const { u, pont } = await ouvrir();
    const synchroniser = vi.spyOn(pont, "synchroniser");
    await u.click(screen.getByRole("button", { name: /Boîte d'entrée/ }));

    expect(screen.queryByRole("button", { name: /archive Outlook/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Importer un dossier" })).not.toBeInTheDocument();
    const zone = await screen.findByLabelText("Zone de dépôt");
    await u.click(within(zone).getByRole("button", { name: "Synchroniser maintenant" }));

    await waitFor(() => expect(synchroniser).toHaveBeenCalledTimes(1));
    expect(await screen.findByText(/Aperçu : rien n'est synchronisé ici/)).toBeInTheDocument();
  });

  it("explique le glisser-déposer par dossier, prépare les dossiers des projets et montre l'état", async () => {
    const { u, pont } = await ouvrir();
    const preparer = vi.spyOn(pont, "preparerDepot");
    await u.click(screen.getByRole("button", { name: /Réglages/ }));
    await u.click(await screen.findByRole("tab", { name: "Outlook" }));

    expect(await screen.findByText(/Dossier de dépôt :/)).toBeInTheDocument();
    expect(screen.getByText(/Dépôt\\ACF\\AMS/)).toBeInTheDocument();
    expect(screen.getByText(/Il n'y a pas d'arrivée\s+automatique avec le nouvel Outlook/)).toBeInTheDocument();
    await u.click(screen.getByRole("button", { name: "Préparer les dossiers" }));

    await waitFor(() => expect(preparer).toHaveBeenCalled());
    expect(await screen.findByText(/dossiers prêts/)).toBeInTheDocument();
  });

  it("garde la macro pour Outlook classique, repliée, et la copie", async () => {
    const { u, pont } = await ouvrir();
    const ecrire = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, "clipboard", { value: { writeText: ecrire }, configurable: true });
    vi.spyOn(pont, "macroOutlook");
    await u.click(screen.getByRole("button", { name: /Réglages/ }));
    await u.click(await screen.findByRole("tab", { name: "Outlook" }));

    await u.click(await screen.findByText("Outlook classique : macro automatique"));
    expect(screen.getByText(/Alt\+F11/)).toBeInTheDocument();
    await u.click(screen.getByRole("button", { name: "Copier la macro" }));

    await waitFor(() => expect(ecrire).toHaveBeenCalled());
    expect(ecrire.mock.calls[0]![0]).toContain("Application_Startup");
    expect(await screen.findByText(/Macro copiée/)).toBeInTheDocument();
  });
});
