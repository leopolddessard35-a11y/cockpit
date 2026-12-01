namespace Cockpit.Domain.Journal;

/// <summary>
/// Horloge logique hybride du journal d'opérations. Elle garantit que chaque opération d'un appareil
/// est postérieure à la précédente, même si l'heure de Windows recule, et prépare la règle
/// « dernière modification gagne » de la synchronisation (CDC §8).
/// </summary>
public sealed class HorlogeHybride
{
    private readonly Func<DateTimeOffset> _maintenant;
    private readonly Lock _verrou = new();
    private long _physique;
    private int _compteur;

    public HorlogeHybride(string appareil, Func<DateTimeOffset> maintenant)
    {
        if (string.IsNullOrWhiteSpace(appareil))
        {
            throw new ArgumentException("Le nom de l'appareil est vide. Indiquer un identifiant d'appareil.", nameof(appareil));
        }

        Appareil = appareil;
        _maintenant = maintenant ?? throw new ArgumentNullException(nameof(maintenant));
    }

    public string Appareil { get; }

    /// <summary>Horodatage d'une nouvelle opération locale.</summary>
    public Horodatage Tic()
    {
        lock (_verrou)
        {
            var mur = _maintenant().ToUnixTimeMilliseconds();
            if (mur > _physique)
            {
                _physique = mur;
                _compteur = 0;
            }
            else
            {
                _compteur++;
            }

            return new Horodatage(_physique, _compteur, Appareil);
        }
    }

    /// <summary>Prend en compte un horodatage venu d'un autre appareil (synchronisation, phase 4).</summary>
    public void Recevoir(Horodatage distant)
    {
        lock (_verrou)
        {
            var mur = _maintenant().ToUnixTimeMilliseconds();
            var max = Math.Max(Math.Max(_physique, distant.Physique), mur);
            if (max == _physique && max == distant.Physique)
            {
                _compteur = Math.Max(_compteur, distant.Compteur) + 1;
            }
            else if (max == _physique)
            {
                _compteur++;
            }
            else if (max == distant.Physique)
            {
                _compteur = distant.Compteur + 1;
            }
            else
            {
                _compteur = 0;
            }

            _physique = max;
        }
    }
}
