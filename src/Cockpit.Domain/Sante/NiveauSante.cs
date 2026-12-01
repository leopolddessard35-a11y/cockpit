namespace Cockpit.Domain.Sante;

/// <summary>
/// État de santé d'un projet. L'ordre des valeurs sert au tri : le plus critique d'abord.
/// Le vert, l'orange et le rouge de l'interface sont réservés à cet état (CDC §10).
/// </summary>
public enum NiveauSante
{
    Rouge = 0,
    Orange = 1,
    Vert = 2,
}

public static class NiveauSanteExtensions
{
    public static string Libelle(this NiveauSante niveau) => niveau switch
    {
        NiveauSante.Rouge => "Rouge",
        NiveauSante.Orange => "Orange",
        _ => "Vert",
    };
}
