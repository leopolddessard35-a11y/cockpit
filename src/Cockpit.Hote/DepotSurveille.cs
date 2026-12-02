using System.IO.Compression;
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

    private static readonly string[] SousDossiersReserves = ["Importés", "Illisibles"];

    /// <summary>
    /// Fichiers du dépôt, sous-dossiers compris (« Dépôt\ACF\JIRA INT »), hors « Importés » et « Illisibles ». Le sous-dossier est le dossier
    /// d'origine du mail dans votre messagerie : il sert à reconnaître le projet.
    /// </summary>
    private IEnumerable<(string Chemin, string? Dossier)> Fichiers()
    {
        var racine = contexte.Emplacements.Depot;
        if (!Directory.Exists(racine))
        {
            yield break;
        }

        foreach (var chemin in Directory.EnumerateFiles(racine, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var relatif = Path.GetRelativePath(racine, chemin);
            var segments = relatif.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
            if (segments.Length > 1 && SousDossiersReserves.Contains(segments[0], StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            yield return (chemin, segments.Length > 1 ? string.Join('\\', segments[..^1]) : null);
        }
    }

    private static bool EstLisible(string chemin) =>
        LecteurFichiers.ExtensionsAcceptees.Contains(Path.GetExtension(chemin)) || EstArchive(chemin);

    /// <summary>Un .zip de mails : « Télécharger tout » des pièces jointes d'un transfert « en pièce jointe » d'Outlook (décision A60).</summary>
    private static bool EstArchive(string chemin) => string.Equals(Path.GetExtension(chemin), ".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>Fichiers à importer qui attendent dans le dossier (lisibles par Cockpit).</summary>
    public int EnAttente() => Fichiers().Count(f => EstLisible(f.Chemin));

    /// <param name="forcer">Prend aussi les fichiers écrits à l'instant (synchronisation demandée par l'utilisateur).</param>
    public async Task<PassageDepot> PasserAsync(bool forcer = false)
    {
        var dossier = contexte.Emplacements.Depot;
        Directory.CreateDirectory(dossier);
        var lot = new List<(string Nom, byte[] Octets, string? Dossier)>();
        var chemins = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (chemin, dossierOrigine) in Fichiers().ToList())
        {
            if (!EstLisible(chemin) || (!forcer && DateTime.UtcNow - File.GetLastWriteTimeUtc(chemin) < Stabilite))
            {
                continue;
            }

            try
            {
                if (EstArchive(chemin))
                {
                    // Chaque mail du .zip devient un fichier du lot, rangé sous le même dossier d'origine que le .zip.
                    var origine = Path.GetRelativePath(dossier, chemin);
                    using var flux = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.Read);
                    using var archive = new ZipArchive(flux, ZipArchiveMode.Read);
                    foreach (var entree in archive.Entries.Where(e => e.Length > 0 && LecteurFichiers.ExtensionsAcceptees.Contains(Path.GetExtension(e.Name))))
                    {
                        using var contenu = entree.Open();
                        using var memoire = new MemoryStream();
                        await contenu.CopyToAsync(memoire).ConfigureAwait(false);
                        var cleEntree = $"{origine}!{entree.FullName}";
                        lot.Add((cleEntree, memoire.ToArray(), dossierOrigine));
                        chemins[cleEntree] = chemin;
                    }

                    continue;
                }

                // Deux mails de même nom dans deux dossiers restent distincts : la clé est le chemin relatif.
                var cle = Path.GetRelativePath(dossier, chemin);
                lot.Add((cle, await File.ReadAllBytesAsync(chemin).ConfigureAwait(false), dossierOrigine));
                chemins[cle] = chemin;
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
        var deplaces = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (nom, _, dossierOrigine) in lot)
        {
            // Un .zip se range une fois ; s'il contenait un mail illisible, il va dans « Illisibles » pour être examiné.
            var source = chemins[nom];
            if (EstArchive(source) && lot.Where(l => chemins[l.Nom] == source).Any(l => illisibles.Contains(l.Nom)))
            {
                if (deplaces.Add(source)) { Deplacer(source, "Illisibles", dossierOrigine); }
            }
            else if (deplaces.Add(source))
            {
                Deplacer(source, illisibles.Contains(nom) ? "Illisibles" : "Importés", dossierOrigine);
            }
        }

        var auto = compte is null ? (Ranges: 0, Ignores: 0) : contexte.Boite.AppliquerAuto(compte.ImportId);
        return new PassageDepot(lot.Count - illisibles.Count, illisibles.Count, auto.Ranges, auto.Ignores, EnAttente(), compte?.ImportId);
    }

    private void Deplacer(string chemin, string sousDossier, string? dossierOrigine)
    {
        var cible = Path.Combine(contexte.Emplacements.Depot, sousDossier, (dossierOrigine ?? "").Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(cible);
        var destination = Path.Combine(cible, Path.GetFileName(chemin));
        for (var n = 2; File.Exists(destination); n++)
        {
            destination = Path.Combine(cible, $"{Path.GetFileNameWithoutExtension(chemin)} ({n}){Path.GetExtension(chemin)}");
        }

        File.Move(chemin, destination);
    }
}
