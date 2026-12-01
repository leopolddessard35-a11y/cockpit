using Cockpit.Domain.Projets;

namespace Cockpit.Domain.Calendrier;

/// <summary>Nature d'une absence de l'utilisateur (CDC §16).</summary>
public enum TypeAbsence
{
    Conge,
    Rtt,
    AutreAbsence,
}

/// <summary>
/// Période d'absence de l'utilisateur, bornes incluses, avec demi-journées possibles.
/// </summary>
/// <param name="Debut">Premier jour d'absence.</param>
/// <param name="Fin">Dernier jour d'absence (égal ou postérieur au début).</param>
/// <param name="Type">Congé, RTT ou autre absence.</param>
/// <param name="DebutApresMidi">Le premier jour, seul l'après-midi est absent.</param>
/// <param name="FinMidi">Le dernier jour, seul le matin est absent.</param>
public sealed record Absence(
    DateOnly Debut,
    DateOnly Fin,
    TypeAbsence Type,
    bool DebutApresMidi = false,
    bool FinMidi = false) : IEntite
{
    /// <summary>Identifiant global, pour la synchronisation entre appareils (CDC §9).</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    // Initialiseur exécuté à la construction : garantit la cohérence de la période.
    private readonly bool _valide = Valider(Debut, Fin, DebutApresMidi, FinMidi);

    /// <summary>Part de la journée absente : 0, 0,5 ou 1.</summary>
    public decimal FractionAbsente(DateOnly jour)
    {
        if (jour < Debut || jour > Fin)
        {
            return 0m;
        }

        var demi = (jour == Debut && DebutApresMidi) || (jour == Fin && FinMidi);
        return demi ? 0.5m : 1m;
    }

    private static bool Valider(DateOnly debut, DateOnly fin, bool debutApresMidi, bool finMidi)
    {
        if (fin < debut)
        {
            throw new ArgumentException(
                $"La période d'absence se termine le {fin:dd/MM/yyyy}, avant son début le {debut:dd/MM/yyyy}. " +
                "Corriger la date de fin.");
        }

        if (debut == fin && debutApresMidi && finMidi)
        {
            throw new ArgumentException(
                "Une absence d'une seule journée ne peut pas être à la fois « l'après-midi seulement » et « le matin seulement ». " +
                "Choisir une seule demi-journée, ou la journée entière.");
        }

        return true;
    }
}
