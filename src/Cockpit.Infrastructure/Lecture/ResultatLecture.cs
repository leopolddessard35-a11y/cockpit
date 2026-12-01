using Cockpit.Domain.Import;

namespace Cockpit.Infrastructure.Lecture;

/// <summary>
/// Résultat de la lecture d'un fichier : un ou plusieurs contenus (une invitation peut contenir plusieurs réunions,
/// un texte collé plusieurs messages), l'original intact et les pièces jointes, indexées par empreinte.
/// </summary>
public sealed record ResultatLecture(
    string NomFichier,
    string EmpreinteOriginal,
    byte[] Original,
    IReadOnlyList<ContenuImporte> Contenus,
    IReadOnlyDictionary<string, byte[]> PiecesJointes);

/// <summary>
/// Un fichier n'a pas pu être lu. Message destiné à l'utilisateur, avec action de reprise (CDC §10).
/// </summary>
public sealed class LectureImpossibleException(string nomFichier, string raison, Exception? cause = null)
    : Exception($"« {nomFichier} » n'a pas pu être lu : {raison} Le fichier est resté intact. Réessayer, ou l'ignorer.", cause)
{
    public string NomFichier { get; } = nomFichier;
}
