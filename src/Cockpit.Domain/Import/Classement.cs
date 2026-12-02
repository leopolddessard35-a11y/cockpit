using System.Text.RegularExpressions;
using Cockpit.Domain.Projets;

namespace Cockpit.Domain.Import;

public enum Sens
{
    Recu,
    Envoye,
}

public enum TypeCondition
{
    Expediteur,
    Domaine,
    MotCle,

    /// <summary>Préfixe de ticket Jira (« AMS » pour AMS-214) rattaché à un projet.</summary>
    PrefixeTicket,
}

/// <summary>
/// Règle de classement visible et modifiable, créée par une correction de l'utilisateur (CDC §3, §9).
/// </summary>
public sealed record RegleClassement(Guid Id, TypeCondition Type, string Valeur, Guid ProjetId) : IEntite;

/// <summary>Ce qu'il faut savoir d'un projet pour proposer un classement.</summary>
public sealed record ProjetClassable(Guid Id, string Nom, IReadOnlyList<string> DomainesClient, IReadOnlyList<string> MotsCles)
{
    /// <summary>Autres noms qui désignent le projet dans un objet : son client, ses modules.</summary>
    public IReadOnlyList<string> Alias { get; init; } = [];
}

public sealed record ContexteClassement
{
    /// <summary>Adresses d'expédition de l'utilisateur : distinguent envoyé et reçu, et le domaine interne.</summary>
    public IReadOnlyList<string> AdressesUtilisateur { get; init; } = [];
    public IReadOnlyList<ProjetClassable> Projets { get; init; } = [];
    public IReadOnlyList<RegleClassement> Regles { get; init; } = [];

    /// <summary>Préfixe de ticket Jira (« AMS ») → projet, quand un seul projet le porte.</summary>
    public IReadOnlyDictionary<string, Guid> PrefixesTickets { get; init; } = new Dictionary<string, Guid>();

    /// <summary>Projet d'un échange déjà classé du même fil, s'il y en a un.</summary>
    public Guid? ProjetDuFil { get; init; }
}

/// <summary>Jusqu'où l'application range seule les mails à l'import (décision A54).</summary>
public enum NiveauRangement
{
    /// <summary>Rien n'est rangé sans validation.</summary>
    Aucun,

    /// <summary>Seulement les mails dont l'objet nomme le projet entre crochets.</summary>
    Surs,

    /// <summary>Les sûrs, plus les mails d'un fil déjà classé, d'une règle apprise ou du domaine d'un client à un seul projet.</summary>
    Probables,
}

public enum OrigineProposition
{
    /// <summary>Le mail a été glissé dans le dossier du projet (reprend le classement de votre messagerie) : sûr.</summary>
    Dossier,

    /// <summary>Le nom du projet est entre crochets dans l'objet : proposition sûre.</summary>
    Crochets,
    Fil,
    Regle,
    DomaineClient,
    MotCle,
    Aucune,

    /// <summary>Le domaine est celui d'un client qui a plusieurs projets, sans mot-clé pour trancher : à vérifier.</summary>
    DomaineAmbigu,

    /// <summary>Notification de Jira dont le préfixe de ticket appartient à un seul projet : sûr.</summary>
    TicketJira,

    /// <summary>Un mail ordinaire qui cite un ticket dont le préfixe appartient à un seul projet : probable.</summary>
    Ticket,

    /// <summary>Le nom du projet (ou de son client) est écrit dans l'objet, hors crochets : probable.</summary>
    NomDansObjet,
}

/// <summary>Projet proposé et sa raison, affichée à l'utilisateur.</summary>
public sealed record Proposition(Guid? ProjetId, string Raison, OrigineProposition Origine);

/// <summary>
/// Proposition de classement (CDC §3) : fil déjà classé, puis règles apprises (expéditeur, domaine),
/// puis domaine du client, puis mots-clés. L'utilisateur valide ou corrige.
/// </summary>
public static class Classement
{
    /// <summary>
    /// Proposition sûre, que l'on peut ranger sans question : le projet est nommé dans l'objet d'un mail.
    /// Les tableurs, documents et captures restent à valider (ils créent des données).
    /// </summary>
    public static bool EstSure(Proposition proposition, ContenuImporte contenu, NiveauRangement niveau = NiveauRangement.Surs)
    {
        ArgumentNullException.ThrowIfNull(proposition);
        ArgumentNullException.ThrowIfNull(contenu);
        if (niveau == NiveauRangement.Aucun || proposition.ProjetId is null || contenu.Source is not (TypeSource.Mail or TypeSource.Calendrier))
        {
            return false;
        }

        return proposition.Origine is OrigineProposition.Crochets or OrigineProposition.TicketJira or OrigineProposition.Dossier
            || (niveau == NiveauRangement.Probables
                && proposition.Origine is OrigineProposition.Fil or OrigineProposition.Regle or OrigineProposition.DomaineClient
                    or OrigineProposition.Ticket or OrigineProposition.NomDansObjet);
    }

    public static Sens DeterminerSens(ContenuImporte contenu, IReadOnlyList<string> adressesUtilisateur)
    {
        ArgumentNullException.ThrowIfNull(contenu);
        var de = contenu.De?.EmailNormalise;
        return de is not null && adressesUtilisateur.Any(a => string.Equals(a.Trim(), de, StringComparison.OrdinalIgnoreCase))
            ? Sens.Envoye
            : Sens.Recu;
    }

    public static Proposition Proposer(ContenuImporte contenu, ContexteClassement contexte)
    {
        ArgumentNullException.ThrowIfNull(contenu);
        ArgumentNullException.ThrowIfNull(contexte);
        string Nom(Guid id) => contexte.Projets.FirstOrDefault(p => p.Id == id)?.Nom ?? "projet inconnu";

        if (ProjetDuDossier(contenu.Dossier, contexte.Projets) is { } dossier)
        {
            return new Proposition(dossier.Projet.Id, $"Dossier « {dossier.Segment} » : c'est le projet « {dossier.Projet.Nom} ».", OrigineProposition.Dossier);
        }

        if (EtiquettesObjet.Reconnaitre(contenu.Objet, contexte.Projets) is { } etiquette)
        {
            return new Proposition(etiquette.Projet.Id,
                $"Objet : [{etiquette.Etiquette}] désigne « {etiquette.Projet.Nom} ».", OrigineProposition.Crochets);
        }

        if (ProjetDeTicket(contenu, contexte) is { } ticket)
        {
            var jira = NaturesMail.EstNotificationJira(contenu);
            return new Proposition(ticket.Projet, $"Ticket {ticket.Cle} : le préfixe {ticket.Prefixe} appartient à « {Nom(ticket.Projet)} ».",
                jira ? OrigineProposition.TicketJira : OrigineProposition.Ticket);
        }

        if (contexte.ProjetDuFil is { } fil)
        {
            return new Proposition(fil, $"Même fil qu'un échange déjà classé dans « {Nom(fil)} ».", OrigineProposition.Fil);
        }

        var sens = DeterminerSens(contenu, contexte.AdressesUtilisateur);
        var internes = contexte.AdressesUtilisateur.Select(a => new Adresse("", a).Domaine).ToHashSet();
        var correspondants = (sens == Sens.Envoye ? contenu.A.Concat(contenu.Cc) : contenu.De is null ? [] : [contenu.De])
            .Where(a => !internes.Contains(a.Domaine))
            .ToList();
        var role = sens == Sens.Envoye ? "destinataire" : "expéditeur";

        foreach (var regle in contexte.Regles.Where(r => r.Type == TypeCondition.Expediteur))
        {
            if (correspondants.Any(c => c.EmailNormalise == regle.Valeur.Trim().ToLowerInvariant()))
            {
                return new Proposition(regle.ProjetId, $"Règle : {role} {regle.Valeur.ToLowerInvariant()} → « {Nom(regle.ProjetId)} ».", OrigineProposition.Regle);
            }
        }

        foreach (var regle in contexte.Regles.Where(r => r.Type == TypeCondition.Domaine))
        {
            if (correspondants.Any(c => c.Domaine == regle.Valeur.Trim().ToLowerInvariant()))
            {
                return new Proposition(regle.ProjetId, $"Règle : domaine {regle.Valeur.ToLowerInvariant()} → « {Nom(regle.ProjetId)} ».", OrigineProposition.Regle);
            }
        }

        if (ProjetNommeDansObjet(contenu.Objet, contexte.Projets) is { } nomme)
        {
            return new Proposition(nomme.Id, $"Objet : le nom de « {nomme.Nom} » (ou de son client) est écrit dans l'objet.", OrigineProposition.NomDansObjet);
        }

        var texte = Texte.Normaliser($"{contenu.Objet}\n{contenu.Corps}");
        var domaines = correspondants.Select(c => c.Domaine).ToHashSet();
        var clients = contexte.Projets.Where(p => p.DomainesClient.Any(d => domaines.Contains(d.Trim().ToLowerInvariant()))).ToList();
        if (clients.Count > 0)
        {
            var choisi = clients.Count == 1 ? clients[0] : MeilleurParMotsCles(clients, texte, contexte.Regles)?.Projet ?? clients[0];
            var domaine = choisi.DomainesClient.First(d => domaines.Contains(d.Trim().ToLowerInvariant())).ToLowerInvariant();
            var majuscule = char.ToUpperInvariant(role[0]) + role[1..];
            var raison = $"{majuscule} du domaine {domaine}, client de « {choisi.Nom} ».";
            var ambigu = clients.Count > 1 && MeilleurParMotsCles(clients, texte, contexte.Regles) is null;
            if (ambigu)
            {
                raison += " Ce client a plusieurs projets : vérifier le projet proposé.";
            }

            return new Proposition(choisi.Id, raison, ambigu ? OrigineProposition.DomaineAmbigu : OrigineProposition.DomaineClient);
        }

        if (MeilleurParMotsCles(contexte.Projets, texte, contexte.Regles) is { } trouve)
        {
            var raison = trouve.ParRegle
                ? $"Règle : mot-clé « {trouve.MotCle} » → « {trouve.Projet.Nom} »."
                : $"Mot-clé « {trouve.MotCle} » associé à « {trouve.Projet.Nom} ».";
            return new Proposition(trouve.Projet.Id, raison, trouve.ParRegle ? OrigineProposition.Regle : OrigineProposition.MotCle);
        }

        return new Proposition(null, "Aucun projet reconnu : choisir le projet dans la liste.", OrigineProposition.Aucune);
    }

    private sealed record DossierReconnu(ProjetClassable Projet, string Segment);

    /// <summary>
    /// Le projet que désigne le dossier d'origine : chaque segment du chemin, du plus profond au plus haut, est comparé au nom du projet,
    /// de son client ou d'un module (« ACF\AMS » → ACF). Les dossiers « JIRA », « IMPORT »… ne désignent aucun projet.
    /// </summary>
    private static DossierReconnu? ProjetDuDossier(string? dossier, IReadOnlyList<ProjetClassable> projets)
    {
        if (string.IsNullOrWhiteSpace(dossier))
        {
            return null;
        }

        foreach (var segment in dossier.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Reverse())
        {
            var normalise = Texte.Normaliser(segment);
            var trouves = projets.Where(p => p.Alias.Prepend(p.Nom).Any(n => Texte.Normaliser(n) == normalise)).ToList();
            if (trouves.Count == 1)
            {
                return new DossierReconnu(trouves[0], segment);
            }
        }

        return null;
    }

    private sealed record TicketReconnu(Guid Projet, string Cle, string Prefixe);

    /// <summary>Le projet qui porte le préfixe des tickets cités ; <c>null</c> si aucun préfixe connu, ou s'ils désignent deux projets.</summary>
    private static TicketReconnu? ProjetDeTicket(ContenuImporte contenu, ContexteClassement contexte)
    {
        if (contexte.PrefixesTickets.Count == 0 || contenu.Source != TypeSource.Mail)
        {
            return null;
        }

        var trouves = NaturesMail.Tickets(contenu)
            .Select(t => (Cle: t, Prefixe: t[..t.LastIndexOf('-')]))
            .Where(t => contexte.PrefixesTickets.ContainsKey(t.Prefixe.ToUpperInvariant()))
            .ToList();
        var projets = trouves.Select(t => contexte.PrefixesTickets[t.Prefixe.ToUpperInvariant()]).Distinct().ToList();
        return projets.Count == 1 ? new TicketReconnu(projets[0], trouves[0].Cle, trouves[0].Prefixe) : null;
    }

    /// <summary>Le seul projet dont le nom (au moins trois lettres), le client ou un module est écrit dans l'objet.</summary>
    private static ProjetClassable? ProjetNommeDansObjet(string objet, IReadOnlyList<ProjetClassable> projets)
    {
        var texte = Texte.Normaliser(objet ?? "");
        if (texte.Length == 0)
        {
            return null;
        }

        var trouves = projets.Where(p => p.Alias.Prepend(p.Nom).Where(n => Texte.Normaliser(n).Length >= 3).Any(n => Compter(texte, n) > 0)).ToList();
        return trouves.Count == 1 ? trouves[0] : null;
    }

    private sealed record Correspondance(ProjetClassable Projet, string MotCle, int Occurrences, bool ParRegle);

    private static Correspondance? MeilleurParMotsCles(IReadOnlyList<ProjetClassable> projets, string texteNormalise, IReadOnlyList<RegleClassement> regles)
    {
        Correspondance? meilleur = null;
        foreach (var projet in projets)
        {
            var mots = projet.MotsCles.Select(m => (Mot: m, ParRegle: false))
                .Concat(regles.Where(r => r.Type == TypeCondition.MotCle && r.ProjetId == projet.Id).Select(r => (Mot: r.Valeur, ParRegle: true)));
            foreach (var (mot, parRegle) in mots)
            {
                var n = Compter(texteNormalise, mot);
                if (n > 0 && (meilleur is null || n > meilleur.Occurrences || (parRegle && !meilleur.ParRegle && n == meilleur.Occurrences)))
                {
                    meilleur = new Correspondance(projet, mot, n, parRegle);
                }
            }
        }

        return meilleur;
    }

    /// <summary>Occurrences d'un mot-clé en mot entier, sans accents ni casse.</summary>
    private static int Compter(string texteNormalise, string motCle)
    {
        var mot = Texte.Normaliser(motCle);
        if (mot.Length == 0)
        {
            return 0;
        }

        return Regex.Matches(texteNormalise, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(mot)}(?![\p{{L}}\p{{N}}])").Count;
    }
}
