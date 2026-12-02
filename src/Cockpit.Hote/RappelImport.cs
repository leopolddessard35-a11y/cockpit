using Cockpit.Application.Ports;
using Cockpit.Domain.Import;
using Cockpit.Domain.Projets;
using Cockpit.Domain.Calendrier;

namespace Cockpit.Hote;

/// <summary>
/// Rappel « Importer les mails du matin » (CDC §10, décision A43) : à 9 h par défaut, un jour ouvré, si aucun import
/// n'a eu lieu aujourd'hui. Un seul rappel par jour ; un jour férié ou un congé n'en déclenche pas.
/// </summary>
public sealed class RappelImport(IEntrepot entrepot, IHorloge horloge, Func<CalendrierTravail> calendrier)
{
    public const string Message = "Il est temps d'importer les mails du matin : déposer les fichiers dans la fenêtre, ou coller avec Ctrl+V.";

    private DateOnly? _dernierRappel;

    /// <summary>Texte du rappel s'il est dû maintenant, sinon <c>null</c>. Appelé régulièrement par l'hôte.</summary>
    public string? Verifier()
    {
        var maintenant = horloge.Maintenant;
        var jour = horloge.Aujourdhui;
        var heure = (entrepot.Lire<Profil>(Profil.IdUnique) ?? new Profil()).HeureRappelImport;
        if (_dernierRappel == jour || TimeOnly.FromDateTime(maintenant.DateTime) < heure || !calendrier().EstOuvre(jour))
        {
            return null;
        }

        _dernierRappel = jour;
        var dejaImporte = entrepot.Lister<Import>().Any(i => horloge.JourLocal(i.Date) == jour && i.Etat == EtatImport.Actif);
        return dejaImporte ? null : Message;
    }
}
