import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { App } from "../App";
import { FournisseurNotifications } from "../composants/Notifications";
import { creerPontDemo } from "../demo/pontDemo";

async function demarrer() {
  const u = userEvent.setup();
  render(
    <FournisseurNotifications>
      <App pont={creerPontDemo()} />
    </FournisseurNotifications>,
  );
  await screen.findByText("6 à faire");
  return u;
}

async function ouvrirReglages(u: ReturnType<typeof userEvent.setup>, onglet?: string) {
  await u.click(screen.getByRole("button", { name: "Réglages" }));
  await screen.findByRole("tablist", { name: "Sections des réglages" });
  if (onglet) await u.click(screen.getByRole("tab", { name: onglet }));
}

describe("Réglages", () => {
  it("refuse une adresse incomplète puis enregistre le profil", async () => {
    const u = await demarrer();
    await ouvrirReglages(u);
    await u.click(screen.getByRole("button", { name: "Modifier le profil" }));
    const panneau = screen.getByRole("complementary", { name: "Modifier le profil et le calendrier" });
    const adresses = within(panneau).getByLabelText("Vos adresses d'expédition");

    await u.clear(adresses);
    await u.type(adresses, "leopold@");
    await u.click(within(panneau).getByRole("button", { name: "Enregistrer" }));
    expect(await within(panneau).findByText(/« leopold@ » n'est pas une adresse de messagerie complète/)).toBeInTheDocument();

    await u.clear(adresses);
    await u.type(adresses, "leopold@cabinet-conseil.example, l.dessard@cabinet-conseil.example");
    await u.click(within(panneau).getByRole("button", { name: "Enregistrer" }));
    expect(await screen.findByText("Réglages enregistrés.")).toBeInTheDocument();
    expect(screen.getByText("leopold@cabinet-conseil.example, l.dessard@cabinet-conseil.example")).toBeInTheDocument();
  });

  it("saisit un congé depuis la palette et affiche ses jours ouvrés", async () => {
    const u = await demarrer();
    await u.keyboard("{Control>}k{/Control}");
    await u.type(screen.getByRole("textbox", { name: "Rechercher une commande" }), "conge");
    await u.keyboard("{Enter}");

    await u.click(await screen.findByRole("button", { name: "Saisir un congé" }));
    const panneau = screen.getByRole("complementary", { name: "Saisir un congé" });
    const debut = within(panneau).getByLabelText("Premier jour");
    const fin = within(panneau).getByLabelText("Dernier jour");
    await u.clear(debut);
    await u.type(debut, "2026-12-21");
    await u.clear(fin);
    await u.type(fin, "2026-12-24");
    await u.click(within(panneau).getByLabelText("Le dernier jour, absent le matin seulement"));
    await u.click(within(panneau).getByRole("button", { name: "Enregistrer" }));

    expect(await screen.findByText("Congé du lundi 21/12 au jeudi 24/12 enregistré : 3,5 jours ouvrés d'absence.")).toBeInTheDocument();
    expect(screen.getByText("Congé du 21/12 au 24/12 midi (3,5 jours ouvrés)")).toBeInTheDocument();
  });

  it("ajoute un client en nettoyant ses domaines", async () => {
    const u = await demarrer();
    await ouvrirReglages(u, "Clients");
    await u.click(screen.getByRole("button", { name: "Ajouter un client" }));
    const panneau = screen.getByRole("complementary", { name: "Ajouter un client" });

    await u.type(within(panneau).getByLabelText("Nom du client"), "Hôpital du Tarn");
    await u.type(within(panneau).getByLabelText("Domaines de messagerie"), "dsi@hopital-tarn.example");
    await u.click(within(panneau).getByRole("button", { name: "Enregistrer" }));

    expect(await screen.findByText("Client « Hôpital du Tarn » créé.")).toBeInTheDocument();
    expect(screen.getByRole("cell", { name: "hopital-tarn.example" })).toBeInTheDocument();
  });

  it("protège un client qui a des projets", async () => {
    const u = await demarrer();
    await ouvrirReglages(u, "Clients");
    await u.click(screen.getByRole("button", { name: "Modifier Maison Verdier" }));
    await u.click(within(screen.getByRole("complementary", { name: "Modifier « Maison Verdier »" })).getByRole("button", { name: "Supprimer" }));

    expect(await screen.findByText("« Maison Verdier » a 1 projet. Rattacher ces projets à un autre client avant de supprimer celui-ci.")).toBeInTheDocument();
  });

  it("modifie le projet cible d'une règle de classement", async () => {
    const u = await demarrer();
    await ouvrirReglages(u, "Règles de classement");

    await u.selectOptions(screen.getByLabelText("Projet proposé pour julien.fabre@maison-verdier.example"), "Portail Fournisseurs");

    expect(await screen.findByText("Règle modifiée : julien.fabre@maison-verdier.example sera proposé pour « Portail Fournisseurs ».")).toBeInTheDocument();
  });

  it("annule un import récent et refuse un import de plus de 30 jours", async () => {
    const u = await demarrer();
    await ouvrirReglages(u, "Imports");

    expect(screen.getByText("Plus de 30 jours")).toBeInTheDocument();
    await u.click(screen.getAllByRole("button", { name: "Annuler l'import" })[0]!);

    expect(await screen.findByText("Import annulé : ses éléments sont retirés. Les fichiers pourront être réimportés.")).toBeInTheDocument();
    await waitFor(() => expect(screen.getAllByRole("button", { name: "Annuler l'import" })).toHaveLength(1));
  });

  it("ouvre la fiche d'un projet terminé depuis la liste des projets", async () => {
    const u = await demarrer();
    await ouvrirReglages(u, "Projets");

    await u.click(screen.getAllByRole("button", { name: "Ouvrir la fiche" })[0]!);

    expect(await screen.findByRole("tablist", { name: "Sections de la fiche" })).toBeInTheDocument();
  });
});

describe("Recherche dans la palette", () => {
  it("trouve un mail classé et ouvre la fiche sur ses échanges", async () => {
    const u = await demarrer();
    await u.keyboard("{Control>}k{/Control}");
    await u.type(screen.getByRole("textbox", { name: "Rechercher une commande" }), "impact budget");
    const resultat = await screen.findByRole("option", { name: /TR: Demande de changement DC-07 – impact budget/ });
    expect(resultat).toHaveTextContent("Portail Fournisseurs · 30/11");
    await u.click(resultat);

    expect(await screen.findByRole("heading", { level: 1, name: "Portail Fournisseurs" })).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "Échanges" })).toHaveAttribute("aria-selected", "true");
  });
});
