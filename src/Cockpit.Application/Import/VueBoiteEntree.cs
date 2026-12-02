using System.Globalization;
using Cockpit.Application.Ports;
using Cockpit.Domain.Import;
using Cockpit.Domain.Projets;

namespace Cockpit.Application.Import;

// Miroir C# du contrat de l'interface pour la boîte d'entrée (ui/src/pont/contrat.ts).

public sealed record ActionProposeeVue(string Libelle);

public sealed record ElementBoiteVue(
    string Id,
    string Type,
    string Titre,
    string De,
    string? Date,
    string Extrait,
    string? ProjetPropose,
    string Raison,
    IReadOnlyList<ActionProposeeVue> Actions,
    bool EstEnvoye,
    bool AttenteProposee,
    string IndiceAttente,
    string Nature,
    IReadOnlyList<string> Tickets);

public sealed record ProjetChoixVue(string Id, string Nom);

/// <param name="Total">Éléments à valider en tout ; <c>Elements</c> n'en porte que les plus récents (plafond), pour ne pas envoyer des milliers de mails à l'interface.</param>
/// <param name="Surs">Mails à valider dont le projet est nommé entre crochets dans l'objet : rangeables d'un coup.</param>
/// <param name="Archives">Mails à valider datés d'avant le mois dernier : rangés sans action, hors de la vue du jour.</param>
/// <param name="Classes">Classements validés à la main, pour le taux de corrections.</param>
/// <param name="Corriges">Parmi eux, ceux où le projet proposé a été changé.</param>
/// <param name="RangesAutomatiquement">Mails déjà rangés automatiquement, annulables en bloc.</param>
public sealed record VueBoite(IReadOnlyList<ElementBoiteVue> Elements, IReadOnlyList<ProjetChoixVue> Projets, int Total, int Surs, int RangesAutomatiquement, int Classes, int Corriges, int Archives);

/// <summary>Mise en forme de la boîte d'entrée pour l'interface (CDC §3, maquette « Boîte d'entrée »).</summary>
public static class VueBoiteEntree
{
    private const int LongueurExtrait = 160;

    /// <summary>Nombre maximal d'éléments envoyés à l'interface (les plus récents).</summary>
    public const int Plafond = 300;

    public static VueBoite Construire(IEntrepot entrepot, ServiceBoiteEntree boite, IHorloge horloge, bool archives = false)
    {
        ArgumentNullException.ThrowIfNull(entrepot);
        ArgumentNullException.ThrowIfNull(boite);
        var projets = entrepot.Lister<Projet>()
            .Where(p => p.Statut == StatutProjet.Actif)
            .OrderBy(p => p.Nom, StringComparer.Create(CultureInfo.GetCultureInfo("fr-FR"), ignoreCase: true))
            .Select(p => new ProjetChoixVue(p.Id.ToString(), p.Nom))
            .ToList();
        var tous = entrepot.Lister<ElementBoite>();   // une seule lecture : chaque lecture de milliers de mails coûte plusieurs secondes
        var tousAValider = ServiceBoiteEntree.AValider(tous);
        var aValider = tousAValider.Where(e => e.Archive == archives).ToList();
        return new VueBoite(aValider.Take(Plafond).Select(e => Element(e, horloge)).ToList(), projets, aValider.Count, boite.NombreDeSurs(tousAValider),
            tous.Count(e => e.Etat == EtatElement.Valide && e.RangeAutomatiquement),
            ServiceBoiteEntree.TauxDeCorrections(tous).Valides, ServiceBoiteEntree.TauxDeCorrections(tous).Corriges,
            tousAValider.Count(e => e.Archive));
    }

    public static ElementBoiteVue Element(ElementBoite e, IHorloge horloge)
    {
        var c = e.Contenu;
        var envoye = e.Sens == Sens.Envoye;
        var type = c.Source switch
        {
            TypeSource.Mail => envoye ? "Mail envoyé" : "Mail reçu",
            TypeSource.Calendrier => "Réunion",
            TypeSource.Capture => "Capture",
            TypeSource.Tableur => "Tableur",
            TypeSource.Document => "Document",
            TypeSource.SyntheseClaude => "Synthèse Claude",
            _ => "Texte collé",
        };

        return new ElementBoiteVue(
            e.Id.ToString(),
            type,
            string.IsNullOrWhiteSpace(c.Objet) ? c.NomFichier ?? "Sans objet" : c.Objet,
            Provenance(e),
            c.Date is { } d ? horloge.JourLocal(d).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
            Extrait(e, horloge),
            e.Proposition.ProjetId?.ToString(),
            e.Proposition.Raison,
            e.Actions.Select(a => new ActionProposeeVue(a.Libelle)).ToList(),
            envoye,
            e.AttenteProposee,
            !envoye ? "" : e.AttenteProposee ? "une demande a été détectée" : "aucune question détectée",
            e.Nature is { } nature ? NaturesMail.Libelle(nature) : "",
            e.Tickets);
    }

    private static string Provenance(ElementBoite e)
    {
        var c = e.Contenu;
        static string Nom(Adresse a) => string.IsNullOrWhiteSpace(a.Nom) ? a.Email : a.Nom;
        static string Avec(Adresse a) => string.IsNullOrWhiteSpace(a.Domaine) ? Nom(a) : $"{Nom(a)} · {a.Domaine}";

        return c.Source switch
        {
            TypeSource.Mail when e.Sens == Sens.Envoye && c.A.FirstOrDefault() is { } a => $"À {Avec(a)}",
            TypeSource.Mail when c.De is { } de => Avec(de),
            TypeSource.Calendrier => c.De is { } org ? $"Invitation de {Nom(org)}" : "Invitation",
            TypeSource.Capture => "Image déposée ou collée",
            TypeSource.Document => "Devis ou PV déposé",
            TypeSource.Tableur when c.Tableau is { } t =>
                $"Fichier {(c.NomFichier?.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) == true ? "Excel" : "CSV")} · {t.Lignes.Count} ligne{(t.Lignes.Count > 1 ? "s" : "")}",
            TypeSource.TexteColle => c.De is { } auteur ? $"{Nom(auteur)} · texte collé" : "Collage depuis le presse-papiers",
            _ => c.NomFichier ?? "",
        };
    }

    private static string Extrait(ElementBoite e, IHorloge horloge)
    {
        var c = e.Contenu;
        switch (c.Source)
        {
            case TypeSource.Tableur:
                return e.ResumeTableau;
            case TypeSource.Capture:
                return string.IsNullOrWhiteSpace(c.Corps)
                    ? "Aucun texte reconnu : l'image est conservée et consultable."
                    : $"Texte repéré par OCR : « {Raccourcir(c.Corps)} »";
            case TypeSource.Calendrier when c.Reunion is { } r:
                var debut = horloge.EnHeureLocale(r.Debut);
                var fin = r.Fin is { } f ? $" à {Heure(horloge.EnHeureLocale(f))}" : "";
                var lieu = string.IsNullOrWhiteSpace(r.Lieu) ? "" : $" · {r.Lieu}";
                return $"Le {debut:dd/MM} de {Heure(debut)}{fin}{lieu}";
            default:
                return string.IsNullOrWhiteSpace(c.Corps) ? "Message sans texte." : $"« {Raccourcir(c.Corps)} »";
        }
    }

    private static string Heure(DateTimeOffset d) => d.Minute == 0 ? $"{d.Hour} h" : $"{d.Hour} h {d.Minute:00}";

    private static string Raccourcir(string texte)
    {
        var t = string.Join(' ', texte.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return t.Length <= LongueurExtrait ? t : t[..(LongueurExtrait - 1)].TrimEnd() + "…";
    }
}
