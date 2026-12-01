using Cockpit.Application.Ports;
using Cockpit.Domain.Calendrier;
using Cockpit.Domain.Projets;

namespace Cockpit.Application.Saisie;

/// <summary>Calendrier de travail construit à partir des réglages et des congés saisis (CDC §16).</summary>
public static class FournisseurCalendrier
{
    public static CalendrierTravail Construire(IEntrepot entrepot)
    {
        ArgumentNullException.ThrowIfNull(entrepot);
        var profil = entrepot.Lire<Profil>(Profil.IdUnique) ?? new Profil();
        return new CalendrierTravail(
            new OptionsCalendrier(profil.LundiPentecoteTravaille, profil.FeriesAlsaceMoselle),
            entrepot.Lister<Absence>());
    }
}
