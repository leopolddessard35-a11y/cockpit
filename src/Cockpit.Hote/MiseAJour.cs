namespace Cockpit.Hote;

/// <summary>
/// Mise à jour de l'application : les données vivent à part, dans le profil de l'utilisateur, et ne sont jamais touchées par le
/// remplacement des fichiers de Cockpit. Avant la première ouverture avec une nouvelle version, une copie de la base (déjà chiffrée)
/// est mise de côté, car la nouvelle version peut faire évoluer le schéma (décision A43).
/// </summary>
public static class MiseAJour
{
    public const string FichierVersion = "version.txt";

    /// <summary>
    /// À appeler avant d'ouvrir la base. Renvoie le dossier de la copie de sécurité si la version a changé et qu'une base existait,
    /// sinon <c>null</c>.
    /// </summary>
    public static string? SauvegarderAvantMiseAJour(Emplacements emplacements, string versionActuelle)
    {
        var fichier = Path.Combine(emplacements.Racine, FichierVersion);
        var precedente = File.Exists(fichier) ? File.ReadAllText(fichier).Trim() : null;
        string? copie = null;

        if (precedente is not null && precedente != versionActuelle && File.Exists(emplacements.Base))
        {
            copie = Path.Combine(emplacements.Sauvegardes, $"avant-mise-a-jour-{Nettoyer(precedente)}-vers-{Nettoyer(versionActuelle)}");
            Directory.CreateDirectory(copie);
            foreach (var suffixe in new[] { "", "-wal", "-shm" })
            {
                var source = emplacements.Base + suffixe;
                if (File.Exists(source))
                {
                    File.Copy(source, Path.Combine(copie, Path.GetFileName(source)), overwrite: true);
                }
            }

            File.Copy(Path.Combine(emplacements.Racine, "cle.bin"), Path.Combine(copie, "cle.bin"), overwrite: true);
        }

        Directory.CreateDirectory(emplacements.Racine);
        File.WriteAllText(fichier, versionActuelle);
        return copie;
    }

    private static string Nettoyer(string version) => string.Concat(version.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_'));
}
