namespace Cockpit.Domain.Journal;

/// <summary>
/// Entrée du journal d'opérations (CDC §9) : une modification d'un champ d'une entité, horodatée.
/// Le journal sert à l'audit, à l'annulation et à la synchronisation entre appareils (phase 4).
/// </summary>
/// <param name="Id">Identifiant global de l'opération (UUID).</param>
/// <param name="Horloge">Horodatage logique hybride ; contient l'appareil d'origine.</param>
/// <param name="Entite">Type d'entité (« projet », « echange »…).</param>
/// <param name="EntiteId">Identifiant global de l'entité modifiée.</param>
/// <param name="Champ">Champ modifié.</param>
/// <param name="Valeur">Nouvelle valeur sérialisée en JSON, ou <c>null</c> pour un effacement.</param>
public sealed record Operation(Guid Id, Horodatage Horloge, string Entite, Guid EntiteId, string Champ, string? Valeur)
{
    public static Operation Nouvelle(HorlogeHybride horloge, string entite, Guid entiteId, string champ, string? valeur)
    {
        ArgumentNullException.ThrowIfNull(horloge);
        ArgumentException.ThrowIfNullOrWhiteSpace(entite);
        ArgumentException.ThrowIfNullOrWhiteSpace(champ);
        return new Operation(Guid.NewGuid(), horloge.Tic(), entite, entiteId, champ, valeur);
    }
}
