using Cockpit.Application.Ports;
using Cockpit.Application.Import;
using Cockpit.Infrastructure.Lecture;

namespace Cockpit.Hote;

/// <summary>Résultat d'un passage sur le dossier de dépôt.</summary>
public sealed record PassageDepot(int Importes, int Illisibles, int Ranges, int Ignores)
{
    public string? Message =>
        Importes + Illisibles == 0 ? null
        : $"Dossier de dépôt : {Importes} fichier{(Importes > 1 ? "s" : "")} importé{(Importes > 1 ? "s" : "")}" +
          (Ranges > 0 ? $", {Ranges} rangé{(Ranges > 1 ? "s" : "")} automatiquement" : "") +
          (Illisibles > 0 ? $", {Illisibles} illisible{(Illisibles > 1 ? "s" : "")} (rangé{(Illisibles > 1 ? "s" : "")} dans « Illisibles »)" : "") + ".";
}

/// <summary>
/// Dossier de dépôt surveillé (CDC §3) : tout fichier déposé dans <c>%USERPROFILE%\Cockpit\Dépôt</c> est importé comme un glisser-déposer,
/// puis rangé dans « Importés » (ou « Illisibles »). Un fichier encore en cours d'écriture attend le passage suivant.
/// </summary>
public sealed class DepotSurveille(ContexteCockpit contexte)
{
    private static readonly TimeSpan Stabilite = TimeSpan.FromSeconds(3);

    public async Task<PassageDepot> PasserAsync()
    {
        var dossier = contexte.Emplacements.Depot;
        Directory.CreateDirectory(dossier);
        int importes = 0, illisibles = 0, ranges = 0, ignores = 0;
        foreach (var chemin in Directory.EnumerateFiles(dossier).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList())
        {
            if (!LecteurFichiers.ExtensionsAcceptees.Contains(Path.GetExtension(chemin))
                || DateTime.UtcNow - File.GetLastWriteTimeUtc(chemin) < Stabilite)
            {
                continue;
            }

            byte[] octets;
            try
            {
                octets = await File.ReadAllBytesAsync(chemin).ConfigureAwait(false);
            }
            catch (IOException)
            {
                continue;   // verrouillé par l'application qui l'écrit : au prochain passage
            }

            try
            {
                var compte = await contexte.Import.ImporterFichierAsync(Path.GetFileName(chemin), octets).ConfigureAwait(false);
                var auto = contexte.Boite.AppliquerAuto(compte.ImportId);
                ranges += auto.Ranges;
                ignores += auto.Ignores;
                importes++;
                Deplacer(chemin, "Importés");
            }
            catch (LectureImpossibleException)
            {
                illisibles++;
                Deplacer(chemin, "Illisibles");
            }
        }

        return new PassageDepot(importes, illisibles, ranges, ignores);
    }

    private void Deplacer(string chemin, string sousDossier)
    {
        var cible = Path.Combine(contexte.Emplacements.Depot, sousDossier);
        Directory.CreateDirectory(cible);
        var destination = Path.Combine(cible, Path.GetFileName(chemin));
        for (var n = 2; File.Exists(destination); n++)
        {
            destination = Path.Combine(cible, $"{Path.GetFileNameWithoutExtension(chemin)} ({n}){Path.GetExtension(chemin)}");
        }

        File.Move(chemin, destination);
    }
}
