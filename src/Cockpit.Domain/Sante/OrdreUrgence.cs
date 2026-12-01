namespace Cockpit.Domain.Sante;

/// <summary>
/// Ordre « du plus urgent au plus serein » du tableau de bord (CDC §4) et du dossier du lundi (CDC §6) :
/// niveau de santé d'abord, puis prochaine échéance la plus proche ; sans échéance, en dernier du niveau.
/// </summary>
public static class OrdreUrgence
{
    public static int Comparer(NiveauSante niveauA, DateOnly? echeanceA, NiveauSante niveauB, DateOnly? echeanceB)
    {
        var parNiveau = niveauA.CompareTo(niveauB);
        if (parNiveau != 0)
        {
            return parNiveau;
        }

        return (echeanceA, echeanceB) switch
        {
            (null, null) => 0,
            (null, _) => 1,
            (_, null) => -1,
            ({ } a, { } b) => a.CompareTo(b),
        };
    }
}
