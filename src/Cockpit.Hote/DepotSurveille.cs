using Cockpit.Application.Ports;
using Cockpit.Infrastructure.Lecture;

namespace Cockpit.Hote;

/// <summary>Résultat d'un passage sur le dossier de dépôt.</summary>
public sealed record PassageDepot(int Importes, int Illisibles, int Ranges, int Ignores, int EnAttente = 0, Guid? ImportId = null)
{
    public string? Message =>
        Importes + Illisibles == 0 ? null
        : $"Outlook : {Importes} fichier{(Importes > 1 ? "s" : "")} reçu{(Importes > 1 ? "s" : "")}" +
          (Ranges > 0 ? $", {Ranges} rangé{(Ranges > 1 ? "s" : "")} automatiquement" : "") +
          (Illisibles > 0 ? $", {Illisibles} illisible{(Illisibles > 1 ? "s" : "")} (rangé{(Illisibles > 1 ? "s" : "")} dans « Illisibles »)" : "") + ".";
}

/// <summary>
/// Dossier de dépôt surveillé (CDC §3) : la macro Outlook y enregistre chaque mail reçu ou envoyé ; Cockpit les importe, applique le tri
/// intelligent, puis range chaque fichier dans « Importés » (ou « Illisibles »). Un passage = un import, annulable en bloc.
/// Un fichier encore en cours d'écriture attend le passage suivant, sauf si on force.
/// </summary>
public sealed class DepotSurveille(ContexteCockpit contexte)
{
    private static readonly TimeSpan Stabilite = TimeSpan.FromSeconds(3);

    /// <summary>Fichiers à importer qui attendent dans le dossier (lisibles par Cockpit).</summary>
    public int EnAttente()
    {
        var dossier = contexte.Emplacements.Depot;
        return Directory.Exists(dossier) ? Directory.EnumerateFiles(dossier).Count(f => LecteurFichiers.ExtensionsAcceptees.Contains(Path.GetExtension(f))) : 0;
    }

    /// <param name="forcer">Prend aussi les fichiers écrits à l'instant (synchronisation demandée par l'utilisateur).</param>
    public async Task<PassageDepot> PasserAsync(bool forcer = false)
    {
        var dossier = contexte.Emplacements.Depot;
        Directory.CreateDirectory(dossier);
        var lot = new List<(string Nom, byte[] Octets)>();
        var chemins = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var chemin in Directory.EnumerateFiles(dossier).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList())
        {
            if (!LecteurFichiers.ExtensionsAcceptees.Contains(Path.GetExtension(chemin))
                || (!forcer && DateTime.UtcNow - File.GetLastWriteTimeUtc(chemin) < Stabilite))
            {
                continue;
            }

            try
            {
                lot.Add((Path.GetFileName(chemin), await File.ReadAllBytesAsync(chemin).ConfigureAwait(false)));
                chemins[Path.GetFileName(chemin)] = chemin;
            }
            catch (IOException)
            {
                // verrouillé par l'application qui l'écrit : au prochain passage
            }
        }

        if (lot.Count == 0)
        {
            return new PassageDepot(0, 0, 0, 0);
        }

        var (compte, illisibles) = await contexte.Import.ImporterLotAsync($"Outlook ({lot.Count} fichiers)", lot).ConfigureAwait(false);
        foreach (var (nom, _) in lot)
        {
            Deplacer(chemins[nom], illisibles.Contains(nom) ? "Illisibles" : "Importés");
        }

        var auto = compte is null ? (Ranges: 0, Ignores: 0) : contexte.Boite.AppliquerAuto(compte.ImportId);
        return new PassageDepot(lot.Count - illisibles.Count, illisibles.Count, auto.Ranges, auto.Ignores, EnAttente(), compte?.ImportId);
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
