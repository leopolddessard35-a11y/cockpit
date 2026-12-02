/**
 * Règles de recette (phase 2, décision A51), miroir de Cockpit.Domain.Recette : cycle de vie des tests et jauge de
 * préparation. Sert au pont de démonstration et à l'affichage ; dans l'application, c'est l'hôte .NET qui décide
 * (même table de cas dans les tests des deux côtés).
 */
import type { StatutTest } from "./pont/contrat";

export const LIBELLE_STATUT_TEST: Record<StatutTest, string> = {
  "a-preparer": "À préparer", pret: "Prêt", "en-cours": "En cours", ok: "OK", ko: "KO", revalidation: "Revalidation",
};

export const SUIVANTS_TEST: Record<StatutTest, StatutTest[]> = {
  "a-preparer": ["pret"],
  pret: ["en-cours", "a-preparer"],
  "en-cours": ["ok", "ko", "pret"],
  ko: ["revalidation"],
  revalidation: ["ok", "ko"],
  ok: ["en-cours"],
};

export const transitionAutorisee = (de: StatutTest, vers: StatutTest) => de === vers || SUIVANTS_TEST[de].includes(vers);

export function refusTransition(de: StatutTest, vers: StatutTest): string {
  const cible = LIBELLE_STATUT_TEST[vers];
  switch (de) {
    case "ko": return `Un test KO ne devient pas « ${cible} » directement : corriger d'abord (la tâche de correction), puis le passer en revalidation.`;
    case "a-preparer": return `Un test à préparer ne peut pas passer à « ${cible} » : le marquer d'abord « Prêt ».`;
    case "pret": return `Un test prêt ne peut pas passer à « ${cible} » : le démarrer d'abord (« En cours »).`;
    case "ok": return `Un test OK ne peut pas passer à « ${cible} » : le rejouer d'abord (« En cours »).`;
    default: return `Cette transition (« ${LIBELLE_STATUT_TEST[de]} » vers « ${cible} ») n'est pas permise.`;
  }
}

export interface Preparation { prevus: number; ok: number; ko: number; nonJoues: number; jauge: string; sansObstacle: boolean }

export function preparation(statuts: StatutTest[]): Preparation {
  const ok = statuts.filter((s) => s === "ok").length;
  const ko = statuts.filter((s) => s === "ko").length;
  const prevus = statuts.length;
  return { prevus, ok, ko, nonJoues: prevus - ok - ko, jauge: prevus === 0 ? "aucun test prévu" : `${ok} sur ${prevus} tests OK`, sansObstacle: ko === 0 && prevus - ok - ko === 0 };
}

export function obstacle(p: Preparation, livraison: string): string | null {
  if (p.sansObstacle) return null;
  const parties = [
    p.ko > 0 ? `${p.ko} ${p.ko > 1 ? "tests KO" : "test KO"}` : null,
    p.nonJoues > 0 ? `${p.nonJoues} ${p.nonJoues > 1 ? "tests non joués" : "test non joué"}` : null,
  ].filter(Boolean).join(" et ");
  return `« ${livraison} » ne peut pas être prête : ${parties}. Corriger et rejouer ces tests, ou forcer en indiquant un motif.`;
}
