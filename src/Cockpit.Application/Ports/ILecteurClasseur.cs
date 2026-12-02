using Cockpit.Domain.Import;

namespace Cockpit.Application.Ports;

/// <summary>Lecture locale d'un classeur Excel : toutes ses feuilles, la première ligne servant d'en-tête.</summary>
public interface ILecteurClasseur
{
    IReadOnlyList<Tableau> LireFeuilles(byte[] octets);
}
