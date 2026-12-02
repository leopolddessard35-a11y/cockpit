import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { App } from "../App";
import { FournisseurNotifications } from "../composants/Notifications";
import { creerPontDemo } from "../demo/pontDemo";
import type { Pont } from "../pont/contrat";

async function ouvrir(pont: Pont = creerPontDemo()) {
  const u = userEvent.setup();
  render(<FournisseurNotifications><App pont={pont} /></FournisseurNotifications>);
  await screen.findByText("7 à faire");
  await u.click(screen.getByRole("button", { name: /Boîte d'entrée/ }));
  await u.click(await screen.findByRole("button", { name: "Importer une archive Outlook (.pst)" }));
  return { u, panneau: await screen.findByRole("complementary", { name: "Importer une archive Outlook" }) };
}

describe("Import d'une archive Outlook", () => {
  it("fait choisir le fichier, cocher des dossiers, puis importe seulement ce qui est coché", async () => {
    const pont = creerPontDemo();
    const importer = vi.spyOn(pont, "importerArchive");
    const { u, panneau } = await ouvrir(pont);
    expect(within(panneau).queryByRole("checkbox")).not.toBeInTheDocument();   // rien à cocher avant d'avoir choisi l'archive

    await u.click(within(panneau).getByRole("button", { name: "Choisir une archive" }));
    expect(await within(panneau).findByText(/2390 messages/)).toBeInTheDocument();
    const importerBouton = within(panneau).getByRole("button", { name: "Importer les dossiers cochés" });
    expect(importerBouton).toBeDisabled();

    await u.click(within(panneau).getByRole("checkbox", { name: /^RSF/ }));
    await u.click(within(panneau).getByRole("checkbox", { name: /^ACF/ }));
    await u.click(within(panneau).getByRole("button", { name: "Importer jusqu'à 1700 messages" }));

    await waitFor(() => expect(importer).toHaveBeenCalled());
    const [chemin, dossiers, depuis, total] = importer.mock.calls[0]!;
    expect(chemin).toBe("C:\\Mails\\archive-exemple.pst");
    expect([...dossiers].sort()).toEqual(["Boîte de réception/ACF", "Boîte de réception/RSF"]);
    expect(depuis).toMatch(/^2026-09-0?\d|^2026-0[89]/);   // trois mois avant « aujourd'hui »
    expect(total).toBe(1700);
    await waitFor(() => expect(screen.queryByRole("complementary", { name: "Importer une archive Outlook" })).not.toBeInTheDocument());
  });

  it("prévient quand le volume est important et ne propose que la date par défaut de trois mois", async () => {
    const { u, panneau } = await ouvrir();
    await u.click(within(panneau).getByRole("button", { name: "Choisir une archive" }));
    await within(panneau).findByText(/2390 messages/);

    await u.click(within(panneau).getByRole("checkbox", { name: /^ACF/ }));
    expect(within(panneau).queryByText(/à valider un par un/)).not.toBeInTheDocument();   // 940 : sous le seuil
    await u.click(within(panneau).getByRole("checkbox", { name: /^RSF/ }));

    expect(within(panneau).getByRole("status", { name: "" })).toHaveTextContent("Jusqu'à 1700 messages dont ceux sans projet entre crochets resteront à valider un par un");
  });

  it("n'importe rien si l'utilisateur annule dans le sélecteur de fichier", async () => {
    const pont = creerPontDemo();
    vi.spyOn(pont, "choisirArchive").mockResolvedValue(null);
    const { u, panneau } = await ouvrir(pont);

    await u.click(within(panneau).getByRole("button", { name: "Choisir une archive" }));

    await waitFor(() => expect(within(panneau).getByRole("button", { name: "Choisir une archive" })).toBeEnabled());
    expect(within(panneau).queryByRole("checkbox")).not.toBeInTheDocument();
  });

  it("affiche l'erreur claire de l'hôte quand l'archive est illisible", async () => {
    const pont = creerPontDemo();
    vi.spyOn(pont, "analyserArchive").mockRejectedValue(new Error("« abimee.pst » n'a pas pu être lu : ce n'est pas une archive Outlook lisible. Le fichier est resté intact."));
    const { u, panneau } = await ouvrir(pont);

    await u.click(within(panneau).getByRole("button", { name: "Choisir une archive" }));

    expect(await within(panneau).findByRole("alert")).toHaveTextContent("Le fichier est resté intact");
  });

  it("range par défaut les mails dont le projet est entre crochets, et transmet le choix « ne pas importer les autres »", async () => {
    const pont = creerPontDemo();
    const importer = vi.spyOn(pont, "importerArchive");
    const { u, panneau } = await ouvrir(pont);
    await u.click(within(panneau).getByRole("button", { name: "Choisir une archive" }));
    await within(panneau).findByText(/2390 messages/);
    await u.click(within(panneau).getByRole("checkbox", { name: /^ACF/ }));
    expect(within(panneau).getByRole("checkbox", { name: /Ranger tout de suite/ })).toBeChecked();
    expect(within(panneau).getByRole("checkbox", { name: /Ne pas importer les mails sans projet/ })).not.toBeChecked();

    await u.click(within(panneau).getByRole("checkbox", { name: /Ne pas importer les mails sans projet/ }));
    await u.click(within(panneau).getByRole("button", { name: /^Importer jusqu'à/ }));

    await waitFor(() => expect(importer).toHaveBeenCalled());
    expect(importer.mock.calls[0]![4]).toEqual({ rangerAuto: true, ignorerSansProjet: true });
  });
});
