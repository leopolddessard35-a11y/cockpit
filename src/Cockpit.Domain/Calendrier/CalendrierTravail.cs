namespace Cockpit.Domain.Calendrier;

/// <summary>
/// Calendrier de travail propre à l'utilisateur (CDC §16) : semaine du lundi au vendredi,
/// jours fériés français et congés. Tous les délais de Cockpit passent par cette classe.
/// </summary>
/// <remarks>Immuable : créer une nouvelle instance quand les congés ou les options changent.</remarks>
public sealed class CalendrierTravail
{
    // Garde-fou : dix ans de jours parcourus sans trouver de jour ouvré signale des congés incohérents.
    private const int ParcoursMaximal = 3700;

    private readonly OptionsCalendrier _options;
    private readonly IReadOnlyList<Absence> _absences;
    private readonly Dictionary<int, Dictionary<DateOnly, JourFerie>> _feriesParAnnee = new();
    private readonly Lock _verrou = new();

    public CalendrierTravail(OptionsCalendrier? options = null, IEnumerable<Absence>? absences = null)
    {
        _options = options ?? OptionsCalendrier.ParDefaut;
        _absences = absences?.ToList() ?? [];
    }

    public OptionsCalendrier Options => _options;

    public IReadOnlyList<Absence> Absences => _absences;

    /// <summary>Jour férié à cette date, ou <c>null</c>.</summary>
    public JourFerie? Ferie(DateOnly jour) =>
        FeriesDe(jour.Year).TryGetValue(jour, out var ferie) ? ferie : null;

    /// <summary>Indique si le jour compte comme ouvré selon le décompte choisi.</summary>
    /// <remarks>Une demi-journée d'absence laisse le jour ouvré (décision A15).</remarks>
    public bool EstOuvre(DateOnly jour, Decompte decompte = Decompte.Utilisateur)
    {
        if (EstWeekEnd(jour) || Ferie(jour) is not null)
        {
            return false;
        }

        return decompte == Decompte.Ouvre || FractionAbsente(jour) < 1m;
    }

    /// <summary>Part de la journée travaillée : 0, 0,5 ou 1.</summary>
    public decimal FractionTravaillee(DateOnly jour) =>
        EstOuvre(jour, Decompte.Ouvre) ? 1m - FractionAbsente(jour) : 0m;

    /// <summary>
    /// Raison pour laquelle le jour n'est pas ouvré (« Samedi », « Jour férié : Noël », « Congé »),
    /// ou <c>null</c> s'il est ouvré. Sert aux explications affichées à l'utilisateur.
    /// </summary>
    public string? MotifNonOuvre(DateOnly jour)
    {
        if (jour.DayOfWeek == DayOfWeek.Saturday)
        {
            return "Samedi";
        }

        if (jour.DayOfWeek == DayOfWeek.Sunday)
        {
            return "Dimanche";
        }

        if (Ferie(jour) is { } ferie)
        {
            return $"Jour férié : {ferie.Libelle}";
        }

        var absence = _absences.FirstOrDefault(a => a.FractionAbsente(jour) >= 1m);
        return absence?.Type switch
        {
            null => null,
            TypeAbsence.Conge => "Congé",
            TypeAbsence.Rtt => "RTT",
            _ => "Absence",
        };
    }

    /// <summary>
    /// Avance (ou recule si <paramref name="nombre"/> est négatif) d'un nombre de jours ouvrés.
    /// Avec zéro, la date de départ est rendue telle quelle.
    /// </summary>
    public DateOnly AjouterJoursOuvres(DateOnly depart, int nombre, Decompte decompte = Decompte.Utilisateur)
    {
        var pas = Math.Sign(nombre);
        var restant = Math.Abs(nombre);
        var jour = depart;
        var parcourus = 0;
        while (restant > 0)
        {
            jour = jour.AddDays(pas);
            VerifierParcours(++parcourus, depart);
            if (EstOuvre(jour, decompte))
            {
                restant--;
            }
        }

        return jour;
    }

    /// <summary>
    /// Nombre de jours ouvrés écoulés après <paramref name="debut"/> jusqu'à <paramref name="fin"/> incluse.
    /// Exemple : un mail envoyé le lundi 23/11 est « sans réponse depuis 6 jours ouvrés » le mardi 01/12.
    /// Négatif si la fin précède le début.
    /// </summary>
    public int JoursOuvresEntre(DateOnly debut, DateOnly fin, Decompte decompte = Decompte.Utilisateur)
    {
        if (fin < debut)
        {
            return -JoursOuvresEntre(fin, debut, decompte);
        }

        var compte = 0;
        for (var jour = debut.AddDays(1); jour <= fin; jour = jour.AddDays(1))
        {
            if (EstOuvre(jour, decompte))
            {
                compte++;
            }
        }

        return compte;
    }

    /// <summary>
    /// Premier jour ouvré à partir de cette date incluse. Une notification ou une relance prévue un jour
    /// non ouvré est reportée à ce jour (CDC §16).
    /// </summary>
    public DateOnly PremierJourOuvre(DateOnly aPartirDe, Decompte decompte = Decompte.Utilisateur) =>
        Chercher(aPartirDe, +1, decompte);

    /// <summary>
    /// Date rendue telle quelle si elle est ouvrée, sinon dernier jour ouvré qui la précède. Sert à proposer
    /// de déplacer une échéance tombant un jour non ouvré ; l'utilisateur valide (CDC §16).
    /// </summary>
    public DateOnly RamenerAuJourOuvrePrecedent(DateOnly echeance, Decompte decompte = Decompte.Utilisateur) =>
        Chercher(echeance, -1, decompte);

    /// <summary>Capacité d'une période, bornes incluses : jours disponibles sur jours ouvrés.</summary>
    public CapaciteOuvree Capacite(DateOnly debut, DateOnly fin)
    {
        if (fin < debut)
        {
            throw new ArgumentException(
                $"La période se termine le {fin:dd/MM/yyyy}, avant son début le {debut:dd/MM/yyyy}. Corriger la date de fin.");
        }

        var disponible = 0m;
        var ouvres = 0;
        for (var jour = debut; jour <= fin; jour = jour.AddDays(1))
        {
            if (EstOuvre(jour, Decompte.Ouvre))
            {
                ouvres++;
                disponible += FractionTravaillee(jour);
            }
        }

        return new CapaciteOuvree(disponible, ouvres);
    }

    private DateOnly Chercher(DateOnly depart, int pas, Decompte decompte)
    {
        var jour = depart;
        var parcourus = 0;
        while (!EstOuvre(jour, decompte))
        {
            jour = jour.AddDays(pas);
            VerifierParcours(++parcourus, depart);
        }

        return jour;
    }

    private static void VerifierParcours(int parcourus, DateOnly depart)
    {
        if (parcourus > ParcoursMaximal)
        {
            throw new InvalidOperationException(
                $"Aucun jour ouvré n'a été trouvé sur dix ans à partir du {depart:dd/MM/yyyy}. " +
                "Vérifier les congés saisis dans les Réglages : une période trop longue bloque le calcul des délais.");
        }
    }

    private static bool EstWeekEnd(DateOnly jour) =>
        jour.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    private decimal FractionAbsente(DateOnly jour)
    {
        var fraction = 0m;
        foreach (var absence in _absences)
        {
            fraction = Math.Max(fraction, absence.FractionAbsente(jour));
        }

        return fraction;
    }

    private Dictionary<DateOnly, JourFerie> FeriesDe(int annee)
    {
        lock (_verrou)
        {
            if (!_feriesParAnnee.TryGetValue(annee, out var feries))
            {
                feries = JoursFeries.Lister(annee, _options).ToDictionary(f => f.Date);
                _feriesParAnnee[annee] = feries;
            }

            return feries;
        }
    }
}
