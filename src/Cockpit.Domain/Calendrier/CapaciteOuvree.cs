using System.Globalization;

namespace Cockpit.Domain.Calendrier;

/// <summary>
/// Capacité d'une période (sprint, absence) : jours réellement disponibles sur jours ouvrés.
/// Exemple d'affichage du CDC §17 : « 8 jours ouvrés sur 10 ».
/// </summary>
public sealed record CapaciteOuvree(decimal Disponible, int JoursOuvres)
{
    public string Libelle
    {
        get
        {
            var nombre = Disponible.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',');
            var mot = Disponible < 2m ? "jour ouvré" : "jours ouvrés";
            return $"{nombre} {mot} sur {JoursOuvres}";
        }
    }
}
