namespace Cockpit.Domain.Calendrier;

/// <summary>
/// Façon de compter les jours ouvrés (décision A24 du cadrage).
/// </summary>
public enum Decompte
{
    /// <summary>
    /// Exclut week-ends, fériés et jours de congé entiers de l'utilisateur.
    /// Pour : capacité, échéances « sous N jours ouvrés », jour où une relance ou une notification est proposée.
    /// </summary>
    Utilisateur,

    /// <summary>
    /// Exclut seulement les week-ends et les fériés.
    /// Pour : ancienneté d'une attente client, qui continue de vieillir pendant un congé (CDC §16).
    /// </summary>
    Ouvre,
}
