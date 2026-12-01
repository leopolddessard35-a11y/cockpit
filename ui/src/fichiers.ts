import type { FichierDepose } from "./pont/contrat";

/** Formats acceptés par la boîte d'entrée (CDC §3). */
export const FORMATS_ACCEPTES = ".msg,.eml,.ics,.png,.jpg,.jpeg,.csv,.xlsx";

/** Lit des fichiers déposés en base64, pour les transmettre à l'hôte qui les analyse en local. */
export function lireFichiers(fichiers: FileList | File[]): Promise<FichierDepose[]> {
  return Promise.all(
    Array.from(fichiers).map(
      (f) =>
        new Promise<FichierDepose>((resoudre, rejeter) => {
          const lecteur = new FileReader();
          lecteur.onload = () => {
            const url = String(lecteur.result ?? "");
            resoudre({ nom: f.name || "capture.png", contenuBase64: url.slice(url.indexOf(",") + 1) });
          };
          lecteur.onerror = () => rejeter(new Error(`« ${f.name} » n'a pas pu être lu. Réessayer, ou l'ignorer.`));
          lecteur.readAsDataURL(f);
        }),
    ),
  );
}
