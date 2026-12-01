using System.Globalization;

namespace Cockpit.Domain.Journal;

/// <summary>
/// Horodatage logique hybride : heure physique en millisecondes, compteur, appareil.
/// Ordre total : heure, puis compteur, puis nom d'appareil (départage entre postes, phase 4).
/// </summary>
public readonly record struct Horodatage(long Physique, int Compteur, string Appareil) : IComparable<Horodatage>
{
    public int CompareTo(Horodatage autre)
    {
        var c = Physique.CompareTo(autre.Physique);
        if (c != 0)
        {
            return c;
        }

        c = Compteur.CompareTo(autre.Compteur);
        return c != 0 ? c : string.CompareOrdinal(Appareil, autre.Appareil);
    }

    public static bool operator <(Horodatage a, Horodatage b) => a.CompareTo(b) < 0;
    public static bool operator >(Horodatage a, Horodatage b) => a.CompareTo(b) > 0;
    public static bool operator <=(Horodatage a, Horodatage b) => a.CompareTo(b) <= 0;
    public static bool operator >=(Horodatage a, Horodatage b) => a.CompareTo(b) >= 0;

    /// <summary>Forme texte triable par ordre alphabétique : « 001764579600000-00042-poste-a ».</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Physique:D15}-{Compteur:D5}-{Appareil}");

    public static Horodatage Lire(string texte)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(texte);
        var parties = texte.Split('-', 3);
        if (parties.Length != 3
            || !long.TryParse(parties[0], NumberStyles.None, CultureInfo.InvariantCulture, out var physique)
            || !int.TryParse(parties[1], NumberStyles.None, CultureInfo.InvariantCulture, out var compteur))
        {
            throw new FormatException(
                $"L'horodatage « {texte} » n'a pas le format attendu. Le journal d'opérations est peut-être endommagé : restaurer la dernière sauvegarde.");
        }

        return new Horodatage(physique, compteur, parties[2]);
    }
}
