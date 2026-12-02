using Cockpit.Domain.Calendrier;
using Cockpit.Domain.Commun;

namespace Cockpit.Domain.Sante;

/// <summary>
/// Règle de l'indicateur de santé (CDC §4, décisions A6 à A9 et A12).
/// <list type="bullet">
/// <item>Rouge : jalon ou livraison dépassé, budget au-delà du seuil critique, livraison bloquée par un test KO,
/// tâche prioritaire en retard (A28).</item>
/// <item>Orange : échéance sous N jours ouvrés avec tâches ouvertes, budget au-delà du seuil d'alerte, relance client en retard,
/// tâche en retard (A28).</item>
/// <item>Vert : aucune des conditions ci-dessus.</item>
/// </list>
/// </summary>
public sealed class CalculSante(CalendrierTravail calendrier)
{
    private readonly CalendrierTravail _calendrier = calendrier ?? throw new ArgumentNullException(nameof(calendrier));

    public EtatSante Evaluer(SituationProjet situation, DateOnly aujourdhui)
    {
        ArgumentNullException.ThrowIfNull(situation);
        var causes = new List<CauseSante>();

        AjouterEcheancesDepassees(situation, aujourdhui, causes);
        AjouterBudget(situation, causes);
        AjouterLivraisonsBloquees(situation, causes);
        AjouterTachesEnRetard(situation, aujourdhui, causes);
        AjouterEcheancesProches(situation, aujourdhui, causes);
        AjouterRelancesEnRetard(situation, aujourdhui, causes);

        // Tri stable : la plus grave d'abord, l'ordre de détection ensuite.
        var triees = causes.OrderBy(c => c.Niveau).ToList();
        var niveau = triees.Count == 0 ? NiveauSante.Vert : triees[0].Niveau;
        return new EtatSante(niveau, triees);
    }

    private static void AjouterEcheancesDepassees(SituationProjet situation, DateOnly aujourdhui, List<CauseSante> causes)
    {
        foreach (var echeance in situation.Echeances.Where(e => !e.Atteinte && e.Date < aujourdhui).OrderBy(e => e.Date))
        {
            // Vocabulaire de l'utilisateur : une livraison est une MEP (mise en production).
            var nature = echeance.Type == TypeEcheance.Livraison ? "MEP" : "jalon";
            var prevue = echeance.Type == TypeEcheance.Livraison ? "prévue" : "prévu";
            causes.Add(new CauseSante(NiveauSante.Rouge,
                $"Échéance dépassée : {nature} « {echeance.Libelle} » {prevue} le {Formats.JourMois(echeance.Date)}."));
        }
    }

    private static void AjouterBudget(SituationProjet situation, List<CauseSante> causes)
    {
        var budget = situation.Budget;
        if (budget.Ratio is not { } ratio)
        {
            return;
        }

        NiveauSante? niveau = ratio > situation.Seuils.BudgetCritique ? NiveauSante.Rouge
            : ratio > situation.Seuils.BudgetAlerte ? NiveauSante.Orange
            : null;
        if (niveau is null)
        {
            return;
        }

        causes.Add(new CauseSante(niveau.Value,
            $"Budget consommé à {Formats.Pourcentage(ratio)} % du prévu " +
            $"({Formats.Nombre(budget.Consomme)} j sur {Formats.Nombre(budget.Prevu)} j)."));
    }

    private static void AjouterLivraisonsBloquees(SituationProjet situation, List<CauseSante> causes)
    {
        foreach (var livraison in situation.LivraisonsBloquees.Where(l => l.TestsKo.Count > 0))
        {
            var nombre = livraison.TestsKo.Count;
            var liste = nombre == 1
                ? livraison.TestsKo[0]
                : string.Join(", ", livraison.TestsKo.Take(nombre - 1)) + " et " + livraison.TestsKo[^1];
            causes.Add(new CauseSante(NiveauSante.Rouge,
                $"{livraison.Nom} bloquée : {nombre} {Formats.Accorder(nombre, "test", "tests")} KO ({liste})."));
        }
    }

    private static void AjouterTachesEnRetard(SituationProjet situation, DateOnly aujourdhui, List<CauseSante> causes)
    {
        if (!situation.Seuils.TachesEnRetard)
        {
            return;
        }

        var retard = situation.Taches.Where(t => t.Echeance is { } e && e < aujourdhui).OrderBy(t => t.Echeance).ToList();
        Ajouter(retard.Where(t => t.Prioritaire).ToList(), NiveauSante.Rouge, "Tâche prioritaire en retard", "tâches prioritaires en retard");
        Ajouter(retard.Where(t => !t.Prioritaire).ToList(), NiveauSante.Orange, "Tâche en retard", "tâches en retard");

        void Ajouter(List<TacheOuverte> taches, NiveauSante niveau, string singulier, string pluriel)
        {
            if (taches.Count == 0)
            {
                return;
            }

            var premiere = taches[0];
            var date = Formats.JourMois(premiere.Echeance!.Value);
            causes.Add(new CauseSante(niveau, taches.Count == 1
                ? $"{singulier} : « {premiere.Titre} », prévue le {date}."
                : $"{taches.Count} {pluriel}, dont « {premiere.Titre} » prévue le {date}."));
        }
    }

    private void AjouterEcheancesProches(SituationProjet situation, DateOnly aujourdhui, List<CauseSante> causes)
    {
        var seuil = situation.Seuils.JoursEcheanceProche;
        var proches = situation.Echeances
            .Where(e => !e.Atteinte && e.TachesOuvertes > 0 && e.Date >= aujourdhui)
            .Where(e => _calendrier.JoursOuvresEntre(aujourdhui, e.Date, Decompte.Utilisateur) <= seuil)
            .OrderBy(e => e.Date);

        foreach (var echeance in proches)
        {
            var taches = Formats.Accorder(echeance.TachesOuvertes, "tâche ouverte", "tâches ouvertes");
            causes.Add(new CauseSante(NiveauSante.Orange,
                $"Échéance du {Formats.JourMois(echeance.Date)} sous {seuil} jours ouvrés, avec {echeance.TachesOuvertes} {taches}."));
        }
    }

    private void AjouterRelancesEnRetard(SituationProjet situation, DateOnly aujourdhui, List<CauseSante> causes)
    {
        foreach (var attente in situation.Attentes)
        {
            if (attente.RepousseeJusquAu is { } report && report > aujourdhui)
            {
                continue;
            }

            var depart = attente.DerniereRelance is { } relance && relance > attente.EnvoyeLe ? relance : attente.EnvoyeLe;
            // A24 : l'attente vieillit aussi pendant les congés de l'utilisateur.
            var anciennete = _calendrier.JoursOuvresEntre(depart, aujourdhui, Decompte.Ouvre);
            if (anciennete <= attente.DelaiJoursOuvres)
            {
                continue;
            }

            causes.Add(new CauseSante(NiveauSante.Orange,
                $"Relance client en retard : {Formats.MinusculeInitiale(attente.Attendu)} attendue depuis {anciennete} jours ouvrés."));
        }
    }
}
