import { estFormatAccepte, lotsDeFichiers } from "../fichiers";

const fichier = (nom: string, octets = 1000) => new File([new Uint8Array(octets)], nom);

describe("Import de gros volumes", () => {
  it("découpe 5 000 mails en lots de 20 fichiers au plus", () => {
    const lots = lotsDeFichiers(Array.from({ length: 5000 }, (_, i) => fichier(`mail-${i}.msg`)));

    expect(lots).toHaveLength(250);
    expect(Math.max(...lots.map((l) => l.length))).toBe(20);
    expect(lots.flat()).toHaveLength(5000);
  });

  it("limite aussi le poids d'un lot, mais garde un gros fichier seul plutôt que de le perdre", () => {
    const lots = lotsDeFichiers([fichier("a.eml", 20_000_000), fichier("b.eml", 20_000_000), fichier("enorme.msg", 60_000_000)], 20, 24_000_000);

    expect(lots.map((l) => l.map((f) => f.name))).toEqual([["a.eml"], ["b.eml"], ["enorme.msg"]]);
  });

  it("ne produit aucun lot pour une sélection vide", () => {
    expect(lotsDeFichiers([])).toEqual([]);
  });

  it("reconnaît les formats lus, sans tenir compte de la casse", () => {
    expect(["Mail.MSG", "a.eml", "invitation.ics", "budget.xlsx", "tickets.csv", "capture.PNG", "devis.DOCX", "PV lot 2.pdf"].every(estFormatAccepte)).toBe(true);
    expect(["archive.pst", "notes.docx", "dossier"].some(estFormatAccepte)).toBe(false);
  });
});
