import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { App } from "../App";
import { FournisseurNotifications } from "../composants/Notifications";
import { creerPontDemo } from "../demo/pontDemo";

async function ouvrirBoite() {
  const u = userEvent.setup();
  render(
    <FournisseurNotifications>
      <App pont={creerPontDemo()} />
    </FournisseurNotifications>,
  );
  await screen.findByText("7 à faire");
  await u.click(screen.getByRole("button", { name: /^Boîte d'entrée/ }));
  await screen.findByRole("heading", { name: "À valider" });
  return u;
}

const lignes = () => screen.queryAllByRole("listitem").filter((l) => l.classList.contains("in-row"));

describe("Boîte d'entrée", () => {
  it("affiche les éléments à valider avec le projet proposé et sa raison", async () => {
    await ouvrirBoite();

    expect(screen.getByRole("heading", { level: 1, name: "Boîte d'entrée" })).toBeInTheDocument();
    expect(screen.getByText("7 éléments à valider")).toBeInTheDocument();
    const mail = screen.getByRole("listitem", { name: "Mail reçu : [IECD] Demande d'évolution : suivi des formations en ligne" });
    expect(within(mail).getByRole("combobox", { name: "Projet proposé" })).toHaveDisplayValue("IECD");
    expect(within(mail).getByText("Objet : [IECD] désigne « IECD ».")).toBeInTheDocument();
  });

  it("indique le nombre d'éléments à classer dans la barre latérale", async () => {
    await ouvrirBoite();
    expect(within(screen.getByRole("navigation", { name: "Traitement" })).getByRole("button", { name: /Boîte d'entrée/ })).toHaveTextContent("7");
  });

  it("valide avec Entrée puis passe le focus à l'élément suivant", async () => {
    const u = await ouvrirBoite();
    const premiere = lignes()[0]!;
    premiere.focus();

    await u.keyboard("{Enter}");

    expect(await screen.findByText(/^Classé dans ACF · 2 actions ajoutées\./)).toBeInTheDocument();
    await waitFor(() => expect(lignes()).toHaveLength(6));
    await waitFor(() => expect(lignes()[0]).toHaveFocus());
  });

  it("passe à l'élément suivant avec Tab et annule le dernier classement avec Retour arrière", async () => {
    const u = await ouvrirBoite();
    lignes()[0]!.focus();
    await u.keyboard("{Tab}");
    expect(lignes()[1]).toHaveFocus();

    await u.keyboard("{Enter}");
    await waitFor(() => expect(lignes()).toHaveLength(6));
    await u.keyboard("{Backspace}");

    expect(await screen.findByText("Classement annulé : l'élément est de retour dans la boîte d'entrée.")).toBeInTheDocument();
    await waitFor(() => expect(lignes()).toHaveLength(7));
  });

  it("crée une règle quand l'utilisateur corrige le projet, et l'annonce avant de valider", async () => {
    const u = await ouvrirBoite();
    const mail = screen.getByRole("listitem", { name: /^Mail reçu : \[IECD\] Demande d'évolution/ });

    await u.selectOptions(within(mail).getByRole("combobox"), "GARDP");
    expect(within(mail).getByText(/une règle sera créée à la validation/)).toBeInTheDocument();
    await u.click(within(mail).getByRole("button", { name: "Valider" }));

    expect(await screen.findByText(/Règle créée : responsable\.programmes@iecd\.example sera proposé pour « GARDP »/)).toBeInTheDocument();
  });

  it("demande de choisir un projet quand aucun n'est reconnu", async () => {
    await ouvrirBoite();
    const tableur = screen.getByRole("listitem", { name: "Tableur : export-jira-30-11.csv" });

    expect(within(tableur).getByRole("combobox", { name: "Projet" })).toHaveDisplayValue("Choisir un projet…");
    expect(within(tableur).getByRole("button", { name: "Valider" })).toBeDisabled();
  });

  it("propose la case « J'attends une réponse » pré-cochée pour une demande envoyée", async () => {
    const u = await ouvrirBoite();
    const envoye = screen.getByRole("listitem", { name: "Mail envoyé : Fichier de reprise des contrats – lot 2" });
    const caseAttente = within(envoye).getByRole("checkbox", { name: /J'attends une réponse/ });

    expect(caseAttente).toBeChecked();
    await u.click(caseAttente);
    expect(caseAttente).not.toBeChecked();
    expect(within(screen.getByRole("listitem", { name: "Mail envoyé : Compte rendu de la formation PIFI" })).getByRole("checkbox")).not.toBeChecked();
  });

  it("ignore un élément avec une notification annulable", async () => {
    const u = await ouvrirBoite();
    await u.click(within(lignes()[0]!).getByRole("button", { name: "Ignorer" }));

    expect(await screen.findByText("Élément ignoré. Il reste dans l'historique d'import pendant 30 jours.")).toBeInTheDocument();
    await u.click(screen.getByRole("button", { name: "Annuler" }));
    await waitFor(() => expect(lignes()).toHaveLength(7));
  });

  it("affiche « Rien à classer » quand tout est traité", async () => {
    const u = await ouvrirBoite();
    for (let i = 0; i < 7; i++) {
      const premiere = lignes()[0]!;
      const valider = within(premiere).getByRole("button", { name: "Valider" });
      if ((valider as HTMLButtonElement).disabled) {
        await u.click(within(premiere).getByRole("button", { name: "Ignorer" }));
      } else {
        await u.click(valider);
      }
      await waitFor(() => expect(lignes()).toHaveLength(7 - i - 1));
    }

    expect(screen.getByText("Rien à classer", { selector: ".empty p" })).toBeInTheDocument();
    expect(screen.getByText(/7 éléments traités depuis l'ouverture/)).toBeInTheDocument();
  });

  it("transmet les fichiers choisis et affiche le compte rendu", async () => {
    const u = await ouvrirBoite();
    const fichier = new File(["Message-ID: <x@y>"], "dc07.eml", { type: "message/rfc822" });

    await u.upload(screen.getByLabelText("Choisir des fichiers à importer"), fichier);

    expect(await screen.findByText(/^1 fichier reçu\. Aperçu : les fichiers ne sont pas analysés ici/)).toBeInTheDocument();
  });

  it("propose de ranger d'un coup les mails dont le projet est entre crochets, sans créer d'action, et de l'annuler", async () => {
    const u = await ouvrirBoite();
    expect(screen.getByText(/2 mails nomment/)).toBeInTheDocument();

    await u.click(screen.getByRole("button", { name: "Ranger les 2 mails" }));

    expect(await screen.findByText(/2 mails rangés .*Aucune tâche ni attente n'a été créée/)).toBeInTheDocument();
    await waitFor(() => expect(lignes()).toHaveLength(5));
    expect(screen.getByText(/2 mails rangés automatiquement, annulables en bloc/)).toBeInTheDocument();

    await u.click(screen.getByRole("button", { name: "Annuler le rangement automatique" }));

    expect(await screen.findByText("2 mails remis dans la boîte d'entrée.")).toBeInTheDocument();
    await waitFor(() => expect(lignes()).toHaveLength(7));
  });
});
