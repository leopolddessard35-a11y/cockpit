using System.Globalization;
using System.Text.RegularExpressions;
using Cockpit.Domain.Projets;

namespace Cockpit.Domain.Import;

public enum GenreTableau
{
    LignesBudgetaires,
    Jalons,
    Tickets,
    NonReconnu,
}

/// <summary>Ligne budgétaire lue (en jours, décision n° 5) ; une valeur absente reste <c>null</c>.</summary>
public sealed record LigneBudgetaireLue(string Libelle, decimal? Prevu, decimal? Consomme, decimal? ResteAFaire);

public sealed record JalonLu(string Libelle, DateOnly Date);

/// <summary>
/// Ticket d'un outil de support, qui deviendra une tâche du projet (décision A29). Un ticket livré
/// (« Livré en preprod », « Livré en prod ») n'est plus à faire : le client doit le valider, c'est une attente (décision A40).
/// </summary>
public sealed record TicketLu(
    string Reference, string Titre, string? Statut, Priorite Priorite, DateOnly? Echeance, bool Termine, string? Module = null,
    string? CleProjet = null, string? NomProjet = null, IReadOnlyList<string>? Etiquettes = null,
    bool EnAttenteClient = false, DateOnly? MisAJourLe = null);

public sealed record TableauInterprete(
    GenreTableau Genre,
    IReadOnlyList<LigneBudgetaireLue> LignesBudgetaires,
    IReadOnlyList<JalonLu> Jalons,
    IReadOnlyList<string> Avertissements,
    string Resume)
{
    public IReadOnlyList<TicketLu> Tickets { get; init; } = [];
}

/// <summary>
/// Reconnaît le contenu d'un budget ou d'un planning importé d'après ses en-têtes de colonnes (CDC §3).
/// Ce qui n'est pas lisible est signalé, jamais deviné.
/// </summary>
public static partial class InterpretationTableau
{
    [GeneratedRegex(@"^\d+\s*[-–.)]\s*")]
    private static partial Regex NumeroDeStatut();

    private static readonly string[] Libelles = ["ligne budgetaire", "ligne", "libelle", "poste", "lot", "designation", "intitule", "jalon", "etape"];
    private static readonly string[] Prevus = ["prevu", "budget", "budget initial", "charge prevue"];
    private static readonly string[] Consommes = ["consomme", "conso", "realise", "depense"];
    private static readonly string[] Restes = ["reste a faire", "raf", "reste"];
    private static readonly string[] Dates = ["date", "echeance", "date prevue", "jour"];

    // En-têtes courants des exports de tickets (GLPI, Jira, ServiceNow…), en français et en anglais.
    private static readonly string[] References = ["id", "identifiant", "numero", "n°", "no", "reference", "ref", "cle", "key", "issue key", "number", "ticket", "n° ticket", "ticket id"];
    private static readonly string[] Titres = ["titre", "resume", "sujet", "objet", "summary", "title", "short description", "description courte"];
    private static readonly string[] Statuts = ["statut", "etat", "status", "state"];
    private static readonly string[] Priorites = ["priorite", "priority", "urgence", "urgency"];
    // Jira exporte « Component/s » (anglais) ou « Composants » (français).
    private static readonly string[] ModulesTicket = ["module", "composant", "composants", "composant/s", "component", "components", "component/s", "application", "perimetre"];
    private static readonly string[] Echeances = ["date d'echeance", "echeance", "date limite", "due date", "due", "date butoir", "date de resolution prevue"];
    // Un export Jira peut mêler plusieurs projets Jira : leur clé et leur nom servent à répartir les tickets.
    private static readonly string[] ClesProjetExterne = ["cle de projet", "cle du projet", "project key"];
    private static readonly string[] NomsProjetExterne = ["nom du projet", "project name"];
    private static readonly string[] MisesAJour = ["mise a jour", "updated", "modifie le", "derniere modification"];
    private static readonly string[] ColonnesEtiquettes = ["etiquettes", "etiquette", "labels", "label"];
    private static readonly string[] StatutsTermines = ["ferme", "clos", "close", "closed", "resolu", "resolved", "termine", "done", "livre", "annule", "cancelled", "canceled", "rejete", "won't"];

    public static TableauInterprete Interpreter(Tableau tableau, DateOnly reference)
    {
        ArgumentNullException.ThrowIfNull(tableau);
        var colonnes = tableau.Colonnes.Select(NormaliserEnTete).ToList();
        int Trouver(string[] noms) => colonnes.FindIndex(c => noms.Any(n => c == n || c.StartsWith(n + " ", StringComparison.Ordinal)));

        var libelle = Trouver(Libelles);
        var prevu = Trouver(Prevus);
        var consomme = Trouver(Consommes);
        var reste = Trouver(Restes);
        var date = Trouver(Dates);
        var liste = string.Join(", ", tableau.Colonnes);

        if (libelle >= 0 && (prevu >= 0 || consomme >= 0 || reste >= 0))
        {
            var lignes = new List<LigneBudgetaireLue>();
            var avertissements = new List<string>();
            for (var i = 0; i < tableau.Lignes.Count; i++)
            {
                var ligne = tableau.Lignes[i];
                var nom = Cellule(ligne, libelle).Trim();
                if (nom.Length == 0)
                {
                    continue;
                }

                var illisible = new[] { prevu, consomme, reste }.Where(c => c >= 0)
                    .Select(c => Cellule(ligne, c)).FirstOrDefault(v => v.Trim().Length > 0 && LireNombre(v) is null);
                if (illisible is not null)
                {
                    avertissements.Add($"Ligne {i + 1} ignorée : « {illisible.Trim()} » n'est pas un nombre.");
                    continue;
                }

                lignes.Add(new LigneBudgetaireLue(nom, Nombre(ligne, prevu), Nombre(ligne, consomme), Nombre(ligne, reste)));
            }

            var resume = $"{lignes.Count} {(lignes.Count > 1 ? "lignes budgétaires repérées" : "ligne budgétaire repérée")} (colonnes : {liste}).";
            return new TableauInterprete(GenreTableau.LignesBudgetaires, lignes, [], avertissements, resume);
        }

        var colReference = Trouver(References);
        var colTitre = Trouver(Titres);
        if (colReference >= 0 && colTitre >= 0)
        {
            var colonnesTickets = new ColonnesDeTickets(colReference, colTitre, Trouver(Statuts), Trouver(Priorites), Trouver(Echeances), Trouver(ModulesTicket),
                Trouver(ClesProjetExterne), Trouver(NomsProjetExterne), [.. TrouverToutes(colonnes, ColonnesEtiquettes)], Trouver(MisesAJour));
            return InterpreterTickets(tableau, reference, colonnesTickets);
        }

        if (libelle >= 0 && date >= 0)
        {
            var jalons = new List<JalonLu>();
            var avertissements = new List<string>();
            for (var i = 0; i < tableau.Lignes.Count; i++)
            {
                var ligne = tableau.Lignes[i];
                var nom = Cellule(ligne, libelle).Trim();
                if (nom.Length == 0)
                {
                    continue;
                }

                if (LireDate(Cellule(ligne, date), reference) is { } d)
                {
                    jalons.Add(new JalonLu(nom, d));
                }
                else
                {
                    avertissements.Add($"Ligne {i + 1} ignorée : « {Cellule(ligne, date).Trim()} » n'est pas une date.");
                }
            }

            var resume = $"{jalons.Count} {(jalons.Count > 1 ? "jalons repérés" : "jalon repéré")} (colonnes : {liste}).";
            return new TableauInterprete(GenreTableau.Jalons, [], jalons, avertissements, resume);
        }

        return new TableauInterprete(GenreTableau.NonReconnu, [], [], [],
            $"Colonnes non reconnues ({liste}) : choisir à quoi correspond ce fichier.");
    }

    private sealed record ColonnesDeTickets(
        int Reference, int Titre, int Statut, int Priorite, int Echeance, int Module, int CleProjet, int NomProjet, IReadOnlyList<int> Etiquettes, int MiseAJour)
    {
        public IEnumerable<int> Toutes => new[] { Reference, Titre, Statut, Priorite, Echeance, Module, CleProjet, NomProjet, MiseAJour }.Concat(Etiquettes).Where(i => i >= 0).Distinct().Order();
    }

    private static IEnumerable<int> TrouverToutes(List<string> colonnes, string[] noms) =>
        colonnes.Select((c, i) => (c, i)).Where(x => noms.Any(n => x.c == n || x.c.StartsWith(n + " ", StringComparison.Ordinal))).Select(x => x.i);

    /// <summary>
    /// Ne garde d'un export de tickets que les colonnes utiles : un export Jira en compte plus de 600 et
    /// pèse des dizaines de Mo une fois mis en base. Un autre tableau est rendu tel quel.
    /// </summary>
    public static Tableau ReduireAuxTickets(Tableau tableau)
    {
        ArgumentNullException.ThrowIfNull(tableau);
        var colonnes = tableau.Colonnes.Select(NormaliserEnTete).ToList();
        int Trouver(string[] noms) => colonnes.FindIndex(c => noms.Any(n => c == n || c.StartsWith(n + " ", StringComparison.Ordinal)));
        var c = new ColonnesDeTickets(Trouver(References), Trouver(Titres), Trouver(Statuts), Trouver(Priorites), Trouver(Echeances), Trouver(ModulesTicket),
            Trouver(ClesProjetExterne), Trouver(NomsProjetExterne), [.. TrouverToutes(colonnes, ColonnesEtiquettes)], Trouver(MisesAJour));
        if (c.Reference < 0 || c.Titre < 0 || Trouver(Libelles) >= 0 && (Trouver(Prevus) >= 0 || Trouver(Consommes) >= 0 || Trouver(Restes) >= 0))
        {
            return tableau;
        }

        var gardees = c.Toutes.ToList();
        return new Tableau(
            [.. gardees.Select(i => tableau.Colonnes[i])],
            [.. tableau.Lignes.Select(l => (IReadOnlyList<string>)[.. gardees.Select(i => Cellule(l, i))])]);
    }

    private static TableauInterprete InterpreterTickets(Tableau tableau, DateOnly dateReference, ColonnesDeTickets c)
    {
        var colReference = c.Reference;
        var colTitre = c.Titre;
        var colStatut = c.Statut;
        var colPriorite = c.Priorite;
        var colEcheance = c.Echeance;
        var colModule = c.Module;
        var liste = string.Join(", ", c.Toutes.Select(i => tableau.Colonnes[i]).Distinct());
        var tickets = new List<TicketLu>();
        var avertissements = new List<string>();
        for (var i = 0; i < tableau.Lignes.Count; i++)
        {
            var ligne = tableau.Lignes[i];
            var reference = Cellule(ligne, colReference).Trim();
            var titre = Cellule(ligne, colTitre).Trim();
            if (reference.Length == 0 && titre.Length == 0)
            {
                continue;
            }

            if (reference.Length == 0 || titre.Length == 0)
            {
                avertissements.Add($"Ligne {i + 1} ignorée : {(reference.Length == 0 ? "référence" : "titre")} absent{(reference.Length == 0 ? "e" : "")}.");
                continue;
            }

            var statut = colStatut >= 0 ? Cellule(ligne, colStatut).Trim() : "";
            var echeance = colEcheance >= 0 && Cellule(ligne, colEcheance).Trim().Length > 0 ? LireDate(Cellule(ligne, colEcheance), dateReference) : null;
            tickets.Add(new TicketLu(reference, titre, statut.Length == 0 ? null : statut,
                LirePriorite(colPriorite >= 0 ? Cellule(ligne, colPriorite) : ""), echeance, EstTermine(statut),
                colModule >= 0 && Cellule(ligne, colModule).Trim().Length > 0 ? Cellule(ligne, colModule).Trim() : null,
                c.CleProjet >= 0 && Cellule(ligne, c.CleProjet).Trim() is { Length: > 0 } cle ? cle : null,
                c.NomProjet >= 0 && Cellule(ligne, c.NomProjet).Trim() is { Length: > 0 } nomProjet ? nomProjet : null,
                c.Etiquettes.Select(i => Cellule(ligne, i).Trim()).Where(e => e.Length > 0).ToList() is { Count: > 0 } etiquettes ? etiquettes : null,
                EstEnAttenteClient(statut),
                c.MiseAJour >= 0 && Cellule(ligne, c.MiseAJour).Trim().Length > 0 ? LireDate(Cellule(ligne, c.MiseAJour), dateReference) : null));
        }

        var aFaire = tickets.Count(t => !t.Termine && !t.EnAttenteClient);
        var attentes = tickets.Count(t => t.EnAttenteClient);
        var resume = $"{tickets.Count} {(tickets.Count > 1 ? "tickets repérés" : "ticket repéré")}, dont {aFaire} à faire et {attentes} en attente du client (colonnes : {liste}).";
        return new TableauInterprete(GenreTableau.Tickets, [], [], avertissements, resume) { Tickets = tickets };
    }

    /// <summary>Statut sans son numéro de workflow : « 6- Livré en preprod » donne « Livré en preprod ».</summary>
    public static string NomDuStatut(string statut) => NumeroDeStatut().Replace(statut.Trim(), "");

    /// <summary>Livré (en recette, en preprod, en prod) ou estimation transmise : plus rien à faire pour le chef de projet, c'est au client de valider.</summary>
    private static bool EstEnAttenteClient(string statut)
    {
        var s = NumeroDeStatut().Replace(Texte.Normaliser(statut), "");
        // L'estimation transmise au client attend sa validation, comme une livraison attend sa recette (décision A41).
        return s.StartsWith("livre en ", StringComparison.Ordinal) || s.StartsWith("mis en prod", StringComparison.Ordinal)
            || s.StartsWith("estimation a valider", StringComparison.Ordinal);
    }

    private static bool EstTermine(string statut)
    {
        if (EstEnAttenteClient(statut))
        {
            return false;
        }

        // Les workflows numérotent leurs statuts (« 8- Livré en prod », « 9- Terminé ») : le numéro ne compte pas.
        var s = NumeroDeStatut().Replace(Texte.Normaliser(statut), "");
        return s.Length > 0 && StatutsTermines.Any(t => s == t || s.StartsWith(t, StringComparison.Ordinal));
    }

    /// <summary>Haute : urgent, critique, bloquant, haute, P1, P2, highest, high. Basse : basse, faible, low, lowest, P4, P5.</summary>
    private static Priorite LirePriorite(string valeur)
    {
        var v = Texte.Normaliser(valeur);
        if (v.Length == 0)
        {
            return Priorite.Normale;
        }

        string[] hautes = ["urgent", "critique", "bloquant", "tres haute", "plus haute", "haute", "elevee", "highest", "high", "critical", "blocker", "p1", "p2", "1 -", "2 -"];
        string[] basses = ["tres basse", "plus basse", "basse", "faible", "lowest", "low", "minor", "p4", "p5", "4 -", "5 -"];
        if (hautes.Any(h => v.StartsWith(h, StringComparison.Ordinal)))
        {
            return Priorite.Haute;
        }

        return basses.Any(b => v.StartsWith(b, StringComparison.Ordinal)) ? Priorite.Basse : Priorite.Normale;
    }

    private static string NormaliserEnTete(string entete)
    {
        var n = Texte.Normaliser(entete);
        var parenthese = n.IndexOf('(', StringComparison.Ordinal);
        return (parenthese >= 0 ? n[..parenthese] : n).Trim();
    }

    private static string Cellule(IReadOnlyList<string> ligne, int index) =>
        index >= 0 && index < ligne.Count ? ligne[index] ?? "" : "";

    private static decimal? Nombre(IReadOnlyList<string> ligne, int index) => index < 0 ? null : LireNombre(Cellule(ligne, index));

    /// <summary>« 37,5 », « 37.5 », « 1 250 », « 12 j » ; <c>null</c> si vide ou illisible.</summary>
    public static decimal? LireNombre(string valeur)
    {
        var v = new string(valeur.Where(c => !char.IsWhiteSpace(c)).ToArray()).TrimEnd('j', 'J', '€').Replace(',', '.');
        return v.Length > 0 && decimal.TryParse(v, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)
            ? n
            : null;
    }

    private static DateOnly? LireDate(string valeur, DateOnly reference)
    {
        var v = valeur.Trim();
        if (DateOnly.TryParseExact(v, ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
        {
            return d;
        }

        if (LireDateAbregee(v) is { } abregee)
        {
            return abregee;
        }

        if (DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            return DateOnly.FromDateTime(dt);
        }

        return ExtracteurIndices.Analyser(v, reference).Dates.FirstOrDefault()?.Date;
    }

    private static readonly Dictionary<string, int> Mois = new()
    {
        ["jan"] = 1, ["janv"] = 1, ["janvier"] = 1, ["january"] = 1,
        ["fev"] = 2, ["fevr"] = 2, ["fevrier"] = 2, ["feb"] = 2, ["february"] = 2,
        ["mar"] = 3, ["mars"] = 3, ["march"] = 3,
        ["avr"] = 4, ["avril"] = 4, ["apr"] = 4, ["april"] = 4,
        ["mai"] = 5, ["may"] = 5,
        ["juin"] = 6, ["jun"] = 6, ["june"] = 6,
        ["juil"] = 7, ["juillet"] = 7, ["jul"] = 7, ["july"] = 7,
        ["aout"] = 8, ["aug"] = 8, ["august"] = 8,
        ["sep"] = 9, ["sept"] = 9, ["septembre"] = 9, ["september"] = 9,
        ["oct"] = 10, ["octobre"] = 10, ["october"] = 10,
        ["nov"] = 11, ["novembre"] = 11, ["november"] = 11,
        ["dec"] = 12, ["decembre"] = 12, ["december"] = 12,
    };

    [GeneratedRegex(@"^(\d{1,2})[/\- ]([\p{L}.]+)[/\- ](\d{2}|\d{4})(?:\s.*)?$")]
    private static partial Regex DateAbregee();

    /// <summary>Dates des exports Jira : « 25/sept./26 12:00 AM », « 25/Sep/26 12:00 AM », « 3 déc. 2026 ».</summary>
    private static DateOnly? LireDateAbregee(string valeur)
    {
        var m = DateAbregee().Match(valeur);
        if (!m.Success || !Mois.TryGetValue(Texte.Normaliser(m.Groups[2].Value).Trim('.', ' '), out var mois))
        {
            return null;
        }

        var annee = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        annee = annee < 100 ? 2000 + annee : annee;
        var jour = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        return jour >= 1 && jour <= DateTime.DaysInMonth(annee, mois) ? new DateOnly(annee, mois, jour) : null;
    }
}
