/** Mises en forme d'affichage (aucune règle métier). */
import type { DateIso, NiveauSante } from "./pont/contrat";

const JOURS = ["Dimanche", "Lundi", "Mardi", "Mercredi", "Jeudi", "Vendredi", "Samedi"];

/** « 07/12 » */
export const jourMois = (iso: DateIso) => `${iso.slice(8, 10)}/${iso.slice(5, 7)}`;

/** « Mardi 01/12 » */
export const jourLong = (iso: DateIso) => `${JOURS[new Date(`${iso}T12:00:00Z`).getUTCDay()]} ${jourMois(iso)}`;

/** Écart signé avec le vrai signe moins : « +12 », « −3 », « 0 ». */
export const signe = (n: number) => (n > 0 ? `+${n}` : n < 0 ? `−${Math.abs(n)}` : "0");

/** Nombre de jours entre deux dates (calendaires). */
export const joursEntre = (a: DateIso, b: DateIso) =>
  Math.round((Date.parse(`${b}T12:00:00Z`) - Date.parse(`${a}T12:00:00Z`)) / 864e5);

export const LIBELLE_SANTE: Record<NiveauSante, string> = { rouge: "Rouge", orange: "Orange", vert: "Vert" };
export const CLASSE_SANTE: Record<NiveauSante, string> = { rouge: "h-bad", orange: "h-warn", vert: "h-ok" };

/** Accord simple : « 1 élément », « 3 éléments ». */
export const pluriel = (n: number, singulier: string, plurielForme = `${singulier}s`) =>
  `${n} ${n > 1 ? plurielForme : singulier}`;
