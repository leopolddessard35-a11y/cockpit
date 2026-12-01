namespace Cockpit.Domain.Calendrier;

/// <summary>
/// Réglages optionnels du calendrier de travail (CDC §16).
/// </summary>
/// <param name="LundiPentecoteTravaille">Journée de solidarité : le lundi de Pentecôte devient ouvré.</param>
/// <param name="FeriesAlsaceMoselle">Ajoute le vendredi saint et le 26 décembre (désactivé par défaut).</param>
public sealed record OptionsCalendrier(bool LundiPentecoteTravaille = false, bool FeriesAlsaceMoselle = false)
{
    /// <summary>Calendrier français standard : 11 jours fériés.</summary>
    public static OptionsCalendrier ParDefaut { get; } = new();
}
