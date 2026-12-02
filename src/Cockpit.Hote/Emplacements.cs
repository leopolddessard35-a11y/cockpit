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

    /// <summary>Variable d'environnement qui remplace le dossier de données (vérifications automatiques, essais).</summary>
    public const string VariableRacine = "COCKPIT_RACINE";

    /// <summary><c>%LOCALAPPDATA%\Cockpit</c> et <c>%USERPROFILE%\Cockpit\Dépôt</c>, sauf si <c>COCKPIT_RACINE</c> est définie.</summary>
    public static Emplacements ParDefaut()
    {
        if (Environment.GetEnvironmentVariable(VariableRacine) is { Length: > 0 } racine)
        {
            return new Emplacements(racine, Path.Combine(racine, "Dépôt"));
        }

        return new Emplacements(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cockpit"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Cockpit", "Dépôt"));
    }
}
