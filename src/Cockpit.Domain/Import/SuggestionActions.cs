using Cockpit.Domain.Calendrier;
using Cockpit.Domain.Commun;

namespace Cockpit.Domain.Import;

/// <summary>Attente ouverte dans le même fil, candidate à la clôture par une réponse du client (CDC §7).</summary>
public sealed record AttenteOuverte(Guid Id, string Attendu);

/// <summary>Ce qu'il faut savoir pour proposer des actions à la validation d'un élément.</summary>
public sealed record ContexteSuggestion
{
    public required Sens Sens { get; init; }
    public required IndicesExtraits Indices { get; init; }
    public TableauInterprete? Tableau { get; init; }
    public bool ExpediteurInterne { get; init; }
    public IReadOnlyList<AttenteOuverte> AttentesDuFil { get; init; } = [];
    public int DelaiClientJoursOuvres { get; init; } = 3;
    public required DateOnly Aujourdhui { get; init; }

    /// <summary>Décalage horaire de l'utilisateur, pour dater les réunions et les envois dans son fuseau.</summary>
    public TimeSpan Decalage { get; init; }
    public required CalendrierTravail Calendrier { get; init; }

    /// <summary>Livraisons dont le PV n'est pas encore signé, pour rattacher un PV lu (décision A50).</summary>
    public IReadOnlyList<Livraisons.LivrableConnu> Livrables { get; init; } = [];
}

/// <summary>
/// Actions et échéances suggérées pour un élément importé (CDC §3) : tâches tirées des demandes explicites,
/// jalons des invitations et plannings, lignes budgétaires, attente de réponse, clôture d'attente.
/// L'application propose, l'utilisateur valide.
/// </summary>
public static class SuggestionActions
{
    private const int LongueurTitre = 90;
    private const int MaximumTaches = 3;

    public static IReadOnlyList<ActionSuggeree> Suggerer(ContenuImporte contenu, ContexteSuggestion contexte)
    {
        ArgumentNullException.ThrowIfNull(contenu);
        ArgumentNullException.ThrowIfNull(contexte);
        var actions = new List<ActionSuggeree>();

        switch (contenu.Source)
        {
            case TypeSource.Document:
                actions.AddRange(ActionsDocument(contenu, contexte));
                break;

            case TypeSource.Calendrier when contenu.Reunion is { } reunion:
                var date = DateOnly.FromDateTime(reunion.Debut.ToOffset(contexte.Decalage).DateTime);
                actions.Add(new ActionSuggeree(TypeAction.AjouterJalon,
                    $"Ajouter « {contenu.Objet} » le {Formats.JourMois(date)} aux jalons", date, contenu.Objet));
                break;

            case TypeSource.Tableur when contexte.Tableau is { } tableau:
                actions.Add(tableau.Genre switch
                {
                    GenreTableau.LignesBudgetaires => new ActionSuggeree(TypeAction.MettreAJourBudget,
                        $"Mettre à jour {tableau.LignesBudgetaires.Count} {Formats.Accorder(tableau.LignesBudgetaires.Count, "ligne budgétaire", "lignes budgétaires")}"),
                    GenreTableau.Jalons => new ActionSuggeree(TypeAction.AjouterJalon,
                        $"Ajouter {tableau.Jalons.Count} {Formats.Accorder(tableau.Jalons.Count, "jalon", "jalons")}"),
                    GenreTableau.Tickets => new ActionSuggeree(TypeAction.ImporterTickets,
                        "Créer ou mettre à jour les tâches des tickets (les tickets fermés et inconnus sont ignorés)"),
                    _ => new ActionSuggeree(TypeAction.Archiver, "Archiver le fichier dans le projet"),
                });
                break;

            case TypeSource.Mail when contexte.Sens == Sens.Envoye:
                if (contexte.Indices.Demandes.FirstOrDefault() is { } demande)
                {
                    var relance = contexte.Calendrier.AjouterJoursOuvres(
                        contenu.Date is { } envoi ? DateOnly.FromDateTime(envoi.ToOffset(contexte.Decalage).DateTime) : contexte.Aujourdhui,
                        contexte.DelaiClientJoursOuvres, Decompte.Ouvre);
                    actions.Add(new ActionSuggeree(TypeAction.OuvrirAttente,
                        $"Ouvrir une attente de réponse, à relancer après {contexte.DelaiClientJoursOuvres} jours ouvrés ({Formats.JourMois(relance)})",
                        demande.Butoir, Raccourcir(demande.Phrase)));
                }
                else
                {
                    actions.Add(new ActionSuggeree(TypeAction.Archiver,
                        contenu.PiecesJointes.Count > 0 ? "Rattacher au projet et archiver les pièces jointes" : "Rattacher au projet et archiver"));
                }

                break;

            default:
                if (contenu.Source == TypeSource.Mail && !contexte.ExpediteurInterne && !contenu.ReponseAutomatique)
                {
                    actions.AddRange(contexte.AttentesDuFil.Select(a =>
                        new ActionSuggeree(TypeAction.CloreAttente, $"Clôturer l'attente « {a.Attendu} »", CibleId: a.Id)));
                }

                foreach (var d in contexte.Indices.Demandes.Take(MaximumTaches))
                {
                    var titre = $"Traiter : {Raccourcir(d.Phrase)}";
                    var libelle = d.Butoir is { } butoir
                        ? $"Créer la tâche « {titre} » pour le {Formats.JourMois(butoir)}"
                        : $"Créer la tâche « {titre} »";
                    actions.Add(new ActionSuggeree(TypeAction.CreerTache, libelle, d.Butoir, titre));
                }

                if (actions.Count == 0)
                {
                    actions.Add(new ActionSuggeree(TypeAction.Archiver,
                        contenu.Source == TypeSource.Capture ? "Rattacher la capture au projet" : "Rattacher au projet et archiver"));
                }

                break;
        }

        return actions;
    }

    private static IEnumerable<ActionSuggeree> ActionsDocument(ContenuImporte contenu, ContexteSuggestion contexte)
    {
        var doc = Livraisons.AnalyseDocument.Analyser(contenu.Corps, contenu.NomFichier ?? "");
        string Nombre(decimal? n) => n is null ? "" : n.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        switch (doc.Genre)
        {
            case Livraisons.GenreDocument.Devis:
                var numero = doc.Numero is null ? "sans numéro lu" : $"n° {doc.Numero}";
                yield return new ActionSuggeree(TypeAction.EnregistrerDevis,
                    $"Enregistrer le devis {numero}{(doc.Jours is { } j ? $" ({Formats.Nombre(j)} j)" : "")}{(doc.Signe ? ", signé" : "")} dans le projet",
                    Titre: doc.Objet,
                    Donnees: new Dictionary<string, string>
                    {
                        ["numero"] = doc.Numero ?? "", ["jours"] = Nombre(doc.Jours), ["montant"] = Nombre(doc.MontantEuros),
                        ["date"] = doc.Date?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "", ["signe"] = doc.Signe ? "1" : "0",
                    });
                break;

            case Livraisons.GenreDocument.Pv:
                var livrable = Livraisons.RapprochementPv.Trouver(doc, contenu.Corps, contexte.Livrables);
                var pv = doc.TypePv == Livraisons.TypePv.Mep ? "PV de MEP" : "PV de recette";
                if (livrable is null)
                {
                    yield return new ActionSuggeree(TypeAction.Archiver, $"{pv}{(doc.Numero is null ? "" : $" n° {doc.Numero}")} : aucune livraison reconnue. L'archiver dans le projet, puis le relier à sa livraison depuis la fiche");
                    break;
                }

                var quand = doc.Signe ? $"signé le {Formats.JourMois(doc.DateSignature!.Value)}" : "envoyé au client (aucune signature lue : s'il est signé, le marquer signé dans la fiche)";
                yield return new ActionSuggeree(TypeAction.AssocierPv, $"Relier le {pv} à « {livrable.Libelle} » ({livrable.Projet}) et le marquer {quand}",
                    Titre: livrable.Libelle, CibleId: livrable.JalonId,
                    Donnees: new Dictionary<string, string>
                    {
                        ["etape"] = doc.Signe ? "signe" : "envoye", ["date"] = (doc.DateSignature ?? doc.Date)?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "",
                        ["numero"] = doc.Numero ?? "", ["devis"] = doc.NumerosDevisCites.FirstOrDefault() ?? "",
                    });
                break;

            default:
                yield return new ActionSuggeree(TypeAction.Archiver, "Document non reconnu comme devis ni PV : l'archiver dans le projet");
                break;
        }
    }

    private static string Raccourcir(string phrase)
    {
        var p = phrase.Trim();
        return p.Length <= LongueurTitre ? p : p[..(LongueurTitre - 1)].TrimEnd() + "…";
    }
}
