import type { FichierDepose } from "./pont/contrat";

/** Formats acceptés par la boîte d'entrée (CDC §3). */
export const FORMATS_ACCEPTES = ".msg,.eml,.ics,.png,.jpg,.jpeg,.csv,.xlsx,.docx,.pdf";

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

/** Vrai si le nom a une extension que la boîte d'entrée sait lire. */
export const estFormatAccepte = (nom: string) => FORMATS_ACCEPTES.split(",").some((ext) => nom.toLowerCase().endsWith(ext));

/**
 * Découpe une grosse sélection (un dossier de plusieurs milliers de mails) en lots envoyables à l'hôte :
 * au plus 20 fichiers et 24 Mo par lot, pour ne jamais saturer la mémoire ni le message du pont.
 */
export function lotsDeFichiers(fichiers: File[], maxFichiers = 20, maxOctets = 24 * 1024 * 1024): File[][] {
  const lots: File[][] = [];
  let courant: File[] = [];
  let octets = 0;
  for (const f of fichiers) {
    if (courant.length > 0 && (courant.length >= maxFichiers || octets + f.size > maxOctets)) {
      lots.push(courant);
      courant = [];
      octets = 0;
    }
    courant.push(f);
    octets += f.size;
  }
  if (courant.length > 0) lots.push(courant);
  return lots;
}
