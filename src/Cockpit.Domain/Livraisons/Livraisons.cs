using System.Text.RegularExpressions;
using Cockpit.Domain.Calendrier;
using Cockpit.Domain.Projets;
using Cockpit.Domain.Sante;

namespace Cockpit.Domain.Livraisons;

public enum TypePv
{
    Recette,
    Mep,
}

/// <summary>Où en est une livraison : rien à faire encore, PV à émettre, PV chez le client, facturation à demander, tout est fait.</summary>
public enum EtatLivraison
{
    NonConcernee,
    AVenir,
    PvAEmettre,
    PvAttendu,
    FacturationADemander,
    Terminee,
}

/// <summary>
/// Règle de l'utilisateur : tout jalon dont le libellé parle de « livraison » ou d'« à livrer » (ou qui est une MEP) appelle
/// un PV, de recette ou de mise en production, et c'est le plus souvent un jalon de facturation (décision A49).
/// </summary>
public static partial class Livrables
{
    // « Livraison », « livraisons », « à livrer », « a livrer », « livrer » ; pas « livré » (déjà fait) ni les jalons de PV eux-mêmes.
    [GeneratedRegex(@"\b(livraisons?|a\s+livrer|à\s+livrer|livrer)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MotLivraison();

    [GeneratedRegex(@"\b(pv|proc[eè]s[- ]verbal)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MotPv();

    [GeneratedRegex(@"\b(mep|mise\s+en\s+prod\w*|production|en\s+prod)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MotMep();

    [GeneratedRegex(@"\brecette\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MotRecette();

    /// <summary>Le jalon est une livraison : typé « MEP » dans l'application, ou nommé « livraison » / « à livrer ».</summary>
    public static bool EstLivrable(Jalon jalon)
    {
        ArgumentNullException.ThrowIfNull(jalon);
        if (MotPv().IsMatch(jalon.Libelle))
        {
            return false;   // « PV de recette AMS 2026-2 » est le PV lui-même, pas une livraison de plus
        }

        return jalon.Type == TypeEcheance.Livraison || MotLivraison().IsMatch(jalon.Libelle);
    }

    /// <summary>Un PV est attendu (livrable, sans exception déclarée).</summary>
    public static bool PvAttendu(Jalon jalon) => EstLivrable(jalon) && !jalon.SansPv;

    /// <summary>
    /// PV de recette ou PV de mise en production : le choix de l'utilisateur, sinon déduit du libellé
    /// (« recette » → recette ; « MEP », « production » ou jalon typé MEP → mise en production ; sinon recette).
    /// </summary>
    public static TypePv TypeDePv(Jalon jalon)
    {
        ArgumentNullException.ThrowIfNull(jalon);
        if (jalon.TypePv is { } choisi)
        {
            return choisi;
        }

        if (MotRecette().IsMatch(jalon.Libelle))
        {
            return TypePv.Recette;
        }

        return MotMep().IsMatch(jalon.Libelle) || jalon.Type == TypeEcheance.Livraison ? TypePv.Mep : TypePv.Recette;
    }

    public static string LibellePv(TypePv type) => type == TypePv.Mep ? "PV de MEP" : "PV de recette";

    /// <summary>État d'une livraison à une date donnée.</summary>
    public static EtatLivraison Etat(Jalon jalon, DateOnly aujourdhui)
    {
        ArgumentNullException.ThrowIfNull(jalon);
        if (!PvAttendu(jalon))
        {
            return EtatLivraison.NonConcernee;
        }

        if (jalon.PvSigneLe is not null)
        {
            return !jalon.Facturable || jalon.FacturationDemandeeLe is not null ? EtatLivraison.Terminee : EtatLivraison.FacturationADemander;
        }

        if (jalon.PvEnvoyeLe is not null)
        {
            return EtatLivraison.PvAttendu;
        }

        return jalon.Atteint || jalon.Date <= aujourdhui ? EtatLivraison.PvAEmettre : EtatLivraison.AVenir;
    }
}

/// <summary>Une chose à faire autour d'une livraison : émettre le PV, ou dire à la collègue de facturer.</summary>
public sealed record RappelLivraison(Guid JalonId, Guid ProjetId, EtatLivraison Etat, string Libelle, string Message, DateOnly Depuis, int JoursOuvres);

/// <summary>Rappels « PV à émettre » et « PV signé : prévenir la facturation » (décision A49).</summary>
public static class SuiviLivraisons
{
    public static IReadOnlyList<RappelLivraison> Rappels(IEnumerable<Jalon> jalons, DateOnly aujourdhui, CalendrierTravail calendrier, string nomFacturation)
    {
        ArgumentNullException.ThrowIfNull(jalons);
        ArgumentNullException.ThrowIfNull(calendrier);
        var rappels = new List<RappelLivraison>();
        foreach (var j in jalons)
        {
            var etat = Livrables.Etat(j, aujourdhui);
            if (etat == EtatLivraison.PvAEmettre)
            {
                var type = Livrables.LibellePv(Livrables.TypeDePv(j));
                rappels.Add(new RappelLivraison(j.Id, j.ProjetId, etat, j.Libelle,
                    $"{type} à émettre pour « {j.Libelle} », livré le {j.Date:dd/MM}.", j.Date, Anciennete(calendrier, j.Date, aujourdhui)));
            }
            else if (etat == EtatLivraison.FacturationADemander && j.PvSigneLe is { } signe)
            {
                var qui = string.IsNullOrWhiteSpace(nomFacturation) ? "la facturation" : nomFacturation.Trim();
                rappels.Add(new RappelLivraison(j.Id, j.ProjetId, etat, j.Libelle,
                    $"{Livrables.LibellePv(Livrables.TypeDePv(j))} signé le {signe:dd/MM} : dire à {qui} de facturer « {j.Libelle} ».", signe, Anciennete(calendrier, signe, aujourdhui)));
            }
        }

        // Le plus ancien d'abord : c'est lui qui retarde la facture.
        return [.. rappels.OrderByDescending(r => r.JoursOuvres).ThenBy(r => r.Depuis)];
    }

    private static int Anciennete(CalendrierTravail calendrier, DateOnly depuis, DateOnly aujourdhui) =>
        depuis >= aujourdhui ? 0 : calendrier.JoursOuvresEntre(depuis, aujourdhui, Decompte.Ouvre);
}
