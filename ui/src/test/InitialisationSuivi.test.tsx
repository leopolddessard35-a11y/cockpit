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
  await u.click(screen.getByRole("button", { name: /Livraisons/ }));
  await u.click(await screen.findByRole("button", { name: "Initialiser les devis et PV" }));
  return { u, panneau: await screen.findByRole("complementary", { name: "Initialiser depuis le fichier de suivi" }) };
}

const classeur = () => new File([new Uint8Array([1, 2, 3])], "Suivi.xlsx", { type: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" });

describe("Initialisation des devis et des PV", () => {
  it("propose août 2024, montre ce qui sera repris par projet, puis initialise", async () => {
    const pont = creerPontDemo();
    const analyser = vi.spyOn(pont, "analyserSuivi");
    const initialiser = vi.spyOn(pont, "initialiserSuivi");
    const { u, panneau } = await ouvrir(pont);
    expect(within(panneau).getByLabelText("Reprendre à partir du")).toHaveValue("2024-08-01");
    expect(within(panneau).getByRole("button", { name: "Initialiser" })).toBeDisabled();   // rien à initialiser avant d'avoir choisi le fichier

    await u.upload(within(panneau).getByLabelText("Fichier de suivi"), classeur());

    expect(await within(panneau).findByText(/38 devis et 14 PV à reprendre/)).toBeInTheDocument();
    expect(analyser.mock.calls[0]![0]).toBe("Suivi.xlsx");
    expect(analyser.mock.calls[0]![2]).toBe("2024-08-01");
    const ligneAcf = within(panneau).getByRole("row", { name: /ACF/ });
    expect(within(ligneAcf).getAllByRole("cell").map((c) => c.textContent)).toEqual(["15", "14", "10"]);

    await u.click(within(panneau).getByRole("button", { name: "Initialiser" }));

    await waitFor(() => expect(initialiser).toHaveBeenCalledWith("2024-08-01"));
    expect(await screen.findByText(/Initialisation|Aperçu : rien n'est créé/)).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("complementary", { name: "Initialiser depuis le fichier de suivi" })).not.toBeInTheDocument());
  });

  it("relit le fichier quand la date change et explique clairement un fichier refusé", async () => {
    const pont = creerPontDemo();
    const analyser = vi.spyOn(pont, "analyserSuivi");
    const { u, panneau } = await ouvrir(pont);
    await u.upload(within(panneau).getByLabelText("Fichier de suivi"), classeur());
    await within(panneau).findByText(/à reprendre/);

    analyser.mockRejectedValueOnce(new Error("Ce classeur n'est pas le fichier de suivi attendu. Choisir le bon fichier."));
    const date = within(panneau).getByLabelText("Reprendre à partir du");
    await u.clear(date);
    await u.type(date, "2025-01-01");

    expect(await within(panneau).findByRole("alert")).toHaveTextContent("Choisir le bon fichier");
    expect(within(panneau).getByRole("button", { name: "Initialiser" })).toBeDisabled();
  });
});
