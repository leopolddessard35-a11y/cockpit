using Cockpit.Domain.Commun;

namespace Cockpit.Domain.Sante;

/// <summary>Une raison qui colore l'indicateur, rédigée pour l'utilisateur.</summary>
public sealed record CauseSante(NiveauSante Niveau, string Message);

/// <summary>
/// Résultat du calcul de santé : niveau et causes, la plus grave en premier (décision A9).
/// Aucun calcul caché : chaque couleur s'explique (CDC §4).
/// </summary>
public sealed record EtatSante(NiveauSante Niveau, IReadOnlyList<CauseSante> Causes)
{
    private const string AucuneAlerte = "Aucune condition d'alerte.";

    /// <summary>Raison principale, affichée sur la carte et dans la fiche.</summary>
    public string Raison => Causes.Count == 0 ? AucuneAlerte : Causes[0].Message;

    /// <summary>Texte de l'info-bulle : « Orange : budget à 88 %… », puis les autres causes.</summary>
    public string InfoBulle
    {
        get
        {
            var texte = $"{Niveau.Libelle()} : {Formats.MinusculeInitiale(Raison)}";
            if (Causes.Count <= 1)
            {
                return texte;
            }

            var autres = Causes.Skip(1).Select(c => Formats.MinusculeInitiale(Formats.SansPointFinal(c.Message)));
            return $"{texte} Aussi : {string.Join(" ; ", autres)}.";
        }
    }
}
