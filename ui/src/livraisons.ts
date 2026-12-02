/**
 * Règles de livraison (décision A49), miroir de Cockpit.Domain.Livraisons : « livraison » ou « à livrer » dans le libellé
 * (ou une MEP) appelle un PV de recette ou de MEP. Sert à l'aperçu du formulaire et au pont de démonstration ; dans
 * l'application, c'est l'hôte .NET qui décide (même table de cas dans les tests des deux côtés).
 */
import type { DateIso, EtatLivraison, JalonFiche } from "./pont/contrat";

const MOT_PV = /\b(pv|proc[eè]s[- ]verbal)\b/i;
const MOT_LIVRAISON = /\b(livraisons?|a\s+livrer|à\s+livrer|livrer)\b/i;
const MOT_MEP = /\b(mep|mise\s+en\s+prod\w*|production|en\s+prod)\b/i;
const MOT_RECETTE = /\brecette\b/i;

/** Le jalon est une livraison : typé MEP, ou nommé « livraison » / « à livrer ». Un jalon de PV n'en est pas une. */
export const estLivrable = (libelle: string, type: "jalon" | "livraison") => !MOT_PV.test(libelle) && (type === "livraison" || MOT_LIVRAISON.test(libelle));

/** PV choisi, sinon déduit : « recette » → recette ; « MEP », « production » ou jalon MEP → MEP ; sinon recette. */
export function typeDePv(libelle: string, type: "jalon" | "livraison", choisi: "recette" | "mep" | null): "recette" | "mep" {
  if (choisi) return choisi;
  if (MOT_RECETTE.test(libelle)) return "recette";
  return MOT_MEP.test(libelle) || type === "livraison" ? "mep" : "recette";
}

export const libellePv = (t: "recette" | "mep") => (t === "mep" ? "PV de MEP" : "PV de recette");

export function etatLivraison(
  j: Pick<JalonFiche, "libelle" | "type" | "date" | "atteint" | "sansPv" | "facturable" | "pvEnvoyeLe" | "pvSigneLe" | "facturationDemandeeLe">,
  aujourdhui: DateIso,
): EtatLivraison {
  if (!estLivrable(j.libelle, j.type) || j.sansPv) return "non-concernee";
  if (j.pvSigneLe) return !j.facturable || j.facturationDemandeeLe ? "terminee" : "facturation";
  if (j.pvEnvoyeLe) return "pv-attendu";
  return j.atteint || j.date <= aujourdhui ? "pv-a-emettre" : "a-venir";
}

export const ETATS_LIVRAISON: Record<EtatLivraison, string> = {
  "non-concernee": "",
  "a-venir": "attendu après la livraison",
  "pv-a-emettre": "à émettre",
  "pv-attendu": "chez le client",
  facturation: "facturation à demander",
  terminee: "facturation demandée",
};
