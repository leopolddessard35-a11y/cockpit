namespace Cockpit.Application.Evenements;

/// <summary>Événement interne : chaque action en émet un, les vues abonnées se rafraîchissent (CDC §8).</summary>
public abstract record EvenementCockpit;

public sealed record ImportTermine(Guid ImportId, int Nouveaux, int Doublons) : EvenementCockpit;

public sealed record ElementTraite(Guid ElementId) : EvenementCockpit;

public sealed record ClassementAnnule(Guid ElementId) : EvenementCockpit;

public sealed record ImportAnnule(Guid ImportId) : EvenementCockpit;

public sealed record DonneesProjetModifiees(Guid? ProjetId) : EvenementCockpit;

/// <summary>
/// Bus d'événements en mémoire. Un abonné en erreur n'empêche pas les autres d'être prévenus.
/// </summary>
public sealed class BusEvenements
{
    private readonly Lock _verrou = new();
    private readonly List<Action<EvenementCockpit>> _abonnes = [];

    /// <summary>Appelé quand un abonné lève une exception (journal local des erreurs).</summary>
    public Action<Exception>? SurErreur { get; set; }

    public IDisposable Abonner(Action<EvenementCockpit> abonne)
    {
        ArgumentNullException.ThrowIfNull(abonne);
        lock (_verrou)
        {
            _abonnes.Add(abonne);
        }

        return new Desabonnement(() =>
        {
            lock (_verrou)
            {
                _abonnes.Remove(abonne);
            }
        });
    }

    public void Publier(EvenementCockpit evenement)
    {
        Action<EvenementCockpit>[] copie;
        lock (_verrou)
        {
            copie = [.. _abonnes];
        }

        foreach (var abonne in copie)
        {
            try
            {
                abonne(evenement);
            }
            catch (Exception ex)
            {
                SurErreur?.Invoke(ex);
            }
        }
    }

    private sealed class Desabonnement(Action action) : IDisposable
    {
        private Action? _action = action;

        public void Dispose() => Interlocked.Exchange(ref _action, null)?.Invoke();
    }
}
