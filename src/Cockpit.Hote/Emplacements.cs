namespace Cockpit.Hote;

/// <summary>
/// Emplacements des données sur le poste (décision A22). Tout reste sur le disque local : base chiffrée,
/// coffre des originaux, sauvegardes chiffrées, dossier de dépôt surveillé.
/// </summary>
public sealed record Emplacements(string Racine, string Depot)
{
    public string Base => Path.Combine(Racine, "cockpit.db");
    public string Coffre => Path.Combine(Racine, "coffre");
    public string Sauvegardes => Path.Combine(Racine, "Sauvegardes");
    public string Journal => Path.Combine(Racine, "journal.log");

    /// <summary><c>%LOCALAPPDATA%\Cockpit</c> et <c>%USERPROFILE%\Cockpit\Dépôt</c>.</summary>
    public static Emplacements ParDefaut() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cockpit"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Cockpit", "Dépôt"));
}
