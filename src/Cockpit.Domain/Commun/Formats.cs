using System.Globalization;

namespace Cockpit.Domain.Commun;

/// <summary>
/// Mise en forme française des nombres et des dates affichés à l'utilisateur,
/// indépendante de la culture de la machine.
/// </summary>
public static class Formats
{
    /// <summary>« 125 », « 7,5 ».</summary>
    public static string Nombre(decimal valeur) =>
        valeur.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Pourcentage entier, arrondi au plus proche (« 104 »).</summary>
    public static int Pourcentage(decimal ratio) =>
        (int)Math.Round(ratio * 100m, MidpointRounding.AwayFromZero);

    /// <summary>« 07/12 ».</summary>
    public static string JourMois(DateOnly date) =>
        date.ToString("dd'/'MM", CultureInfo.InvariantCulture);

    /// <summary>Mot au pluriel au-delà de 1 (« 1 tâche », « 3 tâches »).</summary>
    public static string Accorder(decimal nombre, string singulier, string pluriel) =>
        nombre < 2m ? singulier : pluriel;

    /// <summary>Première lettre en minuscule, pour insérer une phrase dans une autre.</summary>
    public static string MinusculeInitiale(string texte) =>
        string.IsNullOrEmpty(texte) ? texte : char.ToLowerInvariant(texte[0]) + texte[1..];

    /// <summary>Retire le point final d'une phrase.</summary>
    public static string SansPointFinal(string texte) => texte.TrimEnd('.');
}
