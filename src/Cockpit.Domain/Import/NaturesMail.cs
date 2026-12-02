using System.Text.RegularExpressions;

namespace Cockpit.Domain.Import;

/// <summary>Ce qu'est un mail, pour ne montrer et ne traiter que ce qui demande quelque chose (décision A57).</summary>
public enum NatureMail
{
    Demande,
    Question,
    Reponse,
    Information,
    Remerciement,
    Reunion,
    Devis,
    Pv,
    Livraison,
    NotificationJira,
    ReponseAutomatique,
}

/// <summary>Résultat de l'analyse d'un mail : sa nature et les tickets qu'il cite.</summary>
public sealed record AnalyseMail(NatureMail Nature, IReadOnlyList<string> Tickets)
{
    public string Libelle => NaturesMail.Libelle(Nature);

    /// <summary>La nature appelle une action (tâche à traiter, attente à fermer) ; sinon le mail se range sans bruit.</summary>
    public bool AppelleUneAction => Nature is NatureMail.Demande or NatureMail.Question or NatureMail.Devis or NatureMail.Pv or NatureMail.Livraison or NatureMail.Reunion;
}

/// <summary>
/// Reconnaissance de la nature d'un mail par ses mots (français et anglais courants) : demande, question, réponse, remerciement,
/// information, devis, PV, livraison, réunion, notification automatique de Jira. Règles lisibles, sans service externe.
/// </summary>
public static partial class NaturesMail
{
    [GeneratedRegex(@"\b([A-Z][A-Z0-9]{1,9})-(\d{1,6})\b", RegexOptions.CultureInvariant)]
    private static partial Regex CleTicket();

    [GeneratedRegex(@"^\s*(re|réf|ref)\s*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PrefixeReponse();

    // Début de l'historique cité : tout ce qui suit n'est pas le message du jour.
    [GeneratedRegex(@"^\s*(de\s*:|from\s*:|le .{3,80} a écrit|on .{3,80} wrote|-{2,}\s*(original|message|message d'origine)|envoy[ée]\s*:|____)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex DebutHistorique();

    [GeneratedRegex(@"pouvez[- ]vous|pourriez[- ]vous|pourrait[- ]on|peux[- ]tu|pourrais[- ]tu|merci de (bien )?(vouloir )?(nous |me |m')?\w+|serait[- ]il possible|nous (vous )?(demandons|souhaitons|aimerions|voudrions)|je (vous )?(demande|souhaite|voudrais|aimerais)|veuillez|priere de|besoin de|nous attendons|could you|can you|please (send|provide|confirm|review)", RegexOptions.CultureInvariant)]
    private static partial Regex MotsDemande();

    [GeneratedRegex(@"(^|[.!?]\s+|\n)(est[- ]ce que|quand|comment|pourquoi|quel(le)?s?|combien|ou |où |qui )\b", RegexOptions.CultureInvariant)]
    private static partial Regex DebutQuestion();

    [GeneratedRegex(@"\b(merci|bien recu|bien reçu|accuse de reception|c'est note|parfait|super|entendu|d'accord|ok pour)\b", RegexOptions.CultureInvariant)]
    private static partial Regex MotsRemerciement();

    [GeneratedRegex(@"\b(devis|propal|proposition commerciale|bon de commande|bdc)\b", RegexOptions.CultureInvariant)]
    private static partial Regex MotsDevis();

    [GeneratedRegex(@"\b(pv|proces[- ]verbal)\b", RegexOptions.CultureInvariant)]
    private static partial Regex MotsPv();

    [GeneratedRegex(@"\b(livraison|livrer|mep|mise en prod\w*|mise en production|deploiement|release)\b", RegexOptions.CultureInvariant)]
    private static partial Regex MotsLivraison();

    [GeneratedRegex(@"\b(reunion|invitation|compte[- ]rendu|point hebdo|comite|copil|webinaire|visio)\b", RegexOptions.CultureInvariant)]
    private static partial Regex MotsReunion();

    public static string Libelle(NatureMail nature) => nature switch
    {
        NatureMail.Demande => "Demande",
        NatureMail.Question => "Question",
        NatureMail.Reponse => "Réponse",
        NatureMail.Information => "Information",
        NatureMail.Remerciement => "Remerciement",
        NatureMail.Reunion => "Réunion",
        NatureMail.Devis => "Devis",
        NatureMail.Pv => "PV",
        NatureMail.Livraison => "Livraison",
        NatureMail.NotificationJira => "Notification Jira",
        _ => "Réponse automatique",
    };

    /// <summary>Clés de tickets (« AMS-214 ») citées dans l'objet puis le corps, sans doublon, dix au plus.</summary>
    public static IReadOnlyList<string> Tickets(ContenuImporte contenu)
    {
        ArgumentNullException.ThrowIfNull(contenu);
        return CleTicket().Matches($"{contenu.Objet}\n{Corps(contenu.Corps)}")
            .Select(m => m.Value).Distinct(StringComparer.Ordinal).Take(10).ToList();
    }

    /// <summary>Préfixes de projet Jira (« AMS » pour AMS-214), sans doublon.</summary>
    public static IReadOnlyList<string> Prefixes(IEnumerable<string> tickets) =>
        tickets.Select(t => t[..t.LastIndexOf('-')]).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>Notification automatique de Jira : expéditeur Jira ou Atlassian, ou objet « [JIRA] ».</summary>
    public static bool EstNotificationJira(ContenuImporte contenu)
    {
        ArgumentNullException.ThrowIfNull(contenu);
        if (contenu.Source != TypeSource.Mail)
        {
            return false;
        }

        // Un mail rangé par l'utilisateur dans un dossier « JIRA » (« JIRA INT », « JIRA CLIENT ») en est une, quel que soit l'expéditeur.
        if (contenu.Dossier is { Length: > 0 } dossier && dossier.Contains("jira", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var de = contenu.De?.EmailNormalise ?? "";
        var local = de.Split('@')[0];
        return de.Contains("atlassian", StringComparison.Ordinal) || local.StartsWith("jira", StringComparison.Ordinal)
            || contenu.Objet.TrimStart().StartsWith("[JIRA]", StringComparison.OrdinalIgnoreCase);
    }

    public static AnalyseMail Analyser(ContenuImporte contenu, Sens sens)
    {
        ArgumentNullException.ThrowIfNull(contenu);
        var tickets = Tickets(contenu);
        if (contenu.ReponseAutomatique)
        {
            return new AnalyseMail(NatureMail.ReponseAutomatique, tickets);
        }

        if (EstNotificationJira(contenu))
        {
            return new AnalyseMail(NatureMail.NotificationJira, tickets);
        }

        if (contenu.Source == TypeSource.Calendrier)
        {
            return new AnalyseMail(NatureMail.Reunion, tickets);
        }

        var objet = Texte.Normaliser(contenu.Objet);
        var nouveau = Corps(contenu.Corps);
        var corps = Texte.Normaliser(nouveau.Length > 1500 ? nouveau[..1500] : nouveau);

        // Un mot fort dans l'objet décide ; sinon ce que dit le message du jour.
        if (MotsDevis().IsMatch(objet))
        {
            return new AnalyseMail(NatureMail.Devis, tickets);
        }

        if (MotsPv().IsMatch(objet))
        {
            return new AnalyseMail(NatureMail.Pv, tickets);
        }

        if (MotsLivraison().IsMatch(objet))
        {
            return new AnalyseMail(NatureMail.Livraison, tickets);
        }

        if (MotsReunion().IsMatch(objet))
        {
            return new AnalyseMail(NatureMail.Reunion, tickets);
        }

        if (MotsDemande().IsMatch(corps))
        {
            return new AnalyseMail(NatureMail.Demande, tickets);
        }

        if (nouveau.Contains('?', StringComparison.Ordinal) || DebutQuestion().IsMatch(corps))
        {
            return new AnalyseMail(NatureMail.Question, tickets);
        }

        if (corps.Length < 260 && MotsRemerciement().IsMatch(corps))
        {
            return new AnalyseMail(NatureMail.Remerciement, tickets);
        }

        if (PrefixeReponse().IsMatch(contenu.Objet) && sens == Sens.Recu)
        {
            return new AnalyseMail(NatureMail.Reponse, tickets);
        }

        if (MotsDevis().IsMatch(corps))
        {
            return new AnalyseMail(NatureMail.Devis, tickets);
        }

        if (MotsPv().IsMatch(corps))
        {
            return new AnalyseMail(NatureMail.Pv, tickets);
        }

        return new AnalyseMail(NatureMail.Information, tickets);
    }

    /// <summary>Le message du jour, sans l'historique cité en dessous.</summary>
    private static string Corps(string corps)
    {
        var m = DebutHistorique().Match(corps ?? "");
        return (m.Success ? corps![..m.Index] : corps ?? "").Trim();
    }
}
