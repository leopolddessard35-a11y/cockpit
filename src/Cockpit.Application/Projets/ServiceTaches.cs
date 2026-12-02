using Cockpit.Application.Evenements;
using Cockpit.Application.Ports;
using Cockpit.Domain.Projets;

namespace Cockpit.Application.Projets;

/// <summary>To-dos de la phase 1 : saisie rapide (Ctrl+Alt+N) et case « fait » de la vue Aujourd'hui (CDC §5).</summary>
public sealed class ServiceTaches(IEntrepot entrepot, IHorloge horloge, BusEvenements bus, Action<Guid>? correctionFaite = null)
{
    /// <summary>Un titre suffit ; le reste se complète plus tard (CDC §5).</summary>
    public Tache SaisieRapide(string titre, Guid? projetId = null, DateOnly? echeance = null)
    {
        if (string.IsNullOrWhiteSpace(titre))
        {
            throw new ArgumentException("Le titre est vide. Saisir quelques mots pour décrire la tâche.", nameof(titre));
        }

        if (projetId is { } id && entrepot.Lire<Projet>(id) is null)
        {
            throw new InvalidOperationException("Ce projet n'existe plus. Choisir un autre projet, ou laisser la tâche sans projet.");
        }

        var tache = new Tache { Titre = titre.Trim(), ProjetId = projetId, Echeance = echeance };
        entrepot.Enregistrer(tache);
        bus.Publier(new DonneesProjetModifiees(projetId));
        return tache;
    }

    public void Marquer(Guid tacheId, bool faite)
    {
        var tache = entrepot.Lire<Tache>(tacheId)
            ?? throw new InvalidOperationException("Cette tâche n'existe plus. Actualiser la vue.");
        entrepot.Enregistrer(tache with { Faite = faite, FaiteLe = faite ? horloge.Aujourdhui : null });
        if (faite && tache.TestId is { } testId)
        {
            correctionFaite?.Invoke(testId);   // la correction d'un test KO est faite : le test passe en revalidation
        }

        bus.Publier(new DonneesProjetModifiees(tache.ProjetId));
    }
}
