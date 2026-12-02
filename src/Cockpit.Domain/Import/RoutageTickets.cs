using Cockpit.Domain.Projets;

namespace Cockpit.Domain.Import;

/// <summary>Tickets d'un même projet de l'outil de tickets, et le projet Cockpit auquel ils sont rattachés (s'il y en a un).</summary>
public sealed record GroupeTickets(string? CleExterne, string? NomExterne, Projet? Projet, string Raison, IReadOnlyList<TicketLu> Tickets)
{
    public int AFaire => Tickets.Count(t => !t.Termine && !t.EnAttenteClient);
    public int EnAttente => Tickets.Count(t => t.EnAttenteClient);
    public int Ouverts => AFaire + EnAttente;
}

/// <summary>
/// Un export Jira peut mêler plusieurs projets Jira (ACF, IECD, GARDP…). Chaque groupe de tickets est rattaché au projet
/// Cockpit qui lui correspond ; ce qui ne correspond à rien est signalé, jamais rangé au hasard (décision A39).
/// Le rattachement se règle en ajoutant la clé ou le nom du projet Jira aux mots-clés du projet Cockpit.
/// </summary>
public static class RoutageTickets
{
    /// <param name="parDefaut">Projet choisi par l'utilisateur : il reçoit tout si l'export ne contient qu'un seul projet Jira.</param>
    public static IReadOnlyList<GroupeTickets> Router(
        IReadOnlyList<TicketLu> tickets, IReadOnlyList<Projet> projets, IReadOnlyDictionary<Guid, Client> clients, Projet? parDefaut)
    {
        ArgumentNullException.ThrowIfNull(tickets);
        var groupes = tickets.GroupBy(t => t.CleProjet ?? "", StringComparer.OrdinalIgnoreCase).ToList();
        if (groupes.Count <= 1)
        {
            var premier = tickets.FirstOrDefault();
            return tickets.Count == 0 ? [] : [new GroupeTickets(premier?.CleProjet, premier?.NomProjet, parDefaut, "projet choisi", tickets)];
        }

        var resultat = new List<GroupeTickets>();
        foreach (var g in groupes)
        {
            var liste = g.ToList();
            var (projet, raison) = Correspondre(g.Key, liste[0].NomProjet, projets, clients);
            resultat.Add(new GroupeTickets(g.Key.Length == 0 ? null : g.Key, liste[0].NomProjet, projet, raison, liste));
        }

        return resultat;
    }

    private static (Projet?, string) Correspondre(string cle, string? nom, IReadOnlyList<Projet> projets, IReadOnlyDictionary<Guid, Client> clients)
    {
        var jira = new[] { cle, nom ?? "" }.Select(Texte.Normaliser).Where(x => x.Length > 0).ToList();
        if (jira.Count == 0)
        {
            return (null, "projet Jira non précisé");
        }

        string Nom(Projet p) => Texte.Normaliser(p.Nom);
        string? Client(Projet p) => clients.TryGetValue(p.ClientId, out var c) ? Texte.Normaliser(c.Nom) : null;
        var nomJira = nom is null ? "" : Texte.Normaliser(nom);

        var niveaux = new (string Raison, Func<Projet, bool> Test)[]
        {
            ("mot-clé", p => p.MotsCles.Select(Texte.Normaliser).Any(m => jira.Contains(m))),
            ("même nom", p => jira.Contains(Nom(p)) || (Client(p) is { } c && jira.Contains(c))),
            ("nom proche", p => nomJira.Length >= 4 && (
                Commence(nomJira, Nom(p)) || (Client(p) is { } c && Commence(nomJira, c)) || (Nom(p).Length >= 4 && Nom(p).StartsWith(nomJira, StringComparison.Ordinal)))),
        };

        foreach (var (raison, test) in niveaux)
        {
            var trouves = projets.Where(test).ToList();
            if (trouves.Count == 1)
            {
                return (trouves[0], raison);
            }

            if (trouves.Count > 1)
            {
                return (null, $"plusieurs projets possibles ({string.Join(", ", trouves.Select(p => p.Nom))})");
            }
        }

        return (null, "aucun projet Cockpit ne correspond");
    }

    /// <summary>« fondation hans wilsdorf - web » commence par « fondation hans wilsdorf » ; « fondation windler » contient « windler ».</summary>
    private static bool Commence(string nomJira, string nomCockpit) =>
        nomCockpit.Length >= 4 &&
        (nomJira == nomCockpit
         || nomJira.StartsWith(nomCockpit + " ", StringComparison.Ordinal)
         || nomJira.Split(' ', '-').Contains(nomCockpit));

    /// <summary>
    /// Module d'un ticket : la colonne « Composants » si elle existe, sinon une étiquette (« AMS_evolution », « PIFI_Sprint1 »)
    /// ou le début du titre (« PIFI - Ralentissements »). Rien n'est déduit si deux modules se disputent le ticket.
    /// </summary>
    public static string? DeduireModule(TicketLu ticket, IReadOnlyList<string> modules)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        if (modules.Count == 0)
        {
            return null;
        }

        string? Parmi(string valeur) => modules.FirstOrDefault(m => string.Equals(m, valeur.Trim(), StringComparison.OrdinalIgnoreCase));
        if (ticket.Module is not null)
        {
            return Parmi(ticket.Module);
        }

        var candidats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var etiquette in ticket.Etiquettes ?? [])
        {
            var debut = etiquette.Split('_', '-', ' ')[0];
            if (Parmi(debut) is { } m)
            {
                candidats.Add(m);
            }
        }

        if (candidats.Count == 0)
        {
            var debutTitre = ticket.Titre.Split([' ', '-', ':', '–'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            if (Parmi(debutTitre) is { } m)
            {
                candidats.Add(m);
            }
        }

        return candidats.Count == 1 ? candidats.First() : null;
    }
}
