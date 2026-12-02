using Cockpit.Domain.Import;
using Cockpit.Domain.Projets;

namespace Cockpit.Domain.Tests.Import;

/// <summary>
/// Export d'un outil de tickets (support et évolutions des projets en run, décision A29) :
/// chaque ticket devient une tâche du projet.
/// </summary>
public class TicketsTests
{
    private static readonly DateOnly Reference = new(2026, 12, 1);

    private static Tableau T(string[] colonnes, params string[][] lignes) =>
        new(colonnes, lignes.Select(l => (IReadOnlyList<string>)l).ToList());

    [Fact]
    public void Reconnait_un_export_en_francais()
    {
        var tableau = T(["ID", "Titre", "Statut", "Priorité", "Date d'échéance"],
            ["4512", "Erreur à l'export CSV", "En cours", "Haute", "27/11/2026"],
            ["4518", "Ajouter un filtre par date", "Nouveau", "Moyenne", ""],
            ["4490", "Lenteur écran Commandes", "Résolu", "Urgente", "20/11/2026"]);

        var resultat = InterpretationTableau.Interpreter(tableau, Reference);

        Assert.Equal(GenreTableau.Tickets, resultat.Genre);
        Assert.Equal(3, resultat.Tickets.Count);
        Assert.Equal(new TicketLu("4512", "Erreur à l'export CSV", "En cours", Priorite.Haute, new DateOnly(2026, 11, 27), Termine: false), resultat.Tickets[0]);
        Assert.Equal(Priorite.Normale, resultat.Tickets[1].Priorite);
        Assert.Null(resultat.Tickets[1].Echeance);
        Assert.True(resultat.Tickets[2].Termine);
        Assert.Equal("3 tickets repérés, dont 2 à faire et 0 en attente du client (colonnes : ID, Titre, Statut, Priorité, Date d'échéance).", resultat.Resume);
    }

    [Fact]
    public void Reconnait_un_export_en_anglais()
    {
        var tableau = T(["Issue key", "Summary", "Status", "Priority", "Due date"],
            ["SUP-12", "Login fails on Edge", "Done", "Low", "2026-11-30"],
            ["SUP-15", "Add CSV export", "To Do", "Highest", "2026-12-10"]);

        var tickets = InterpretationTableau.Interpreter(tableau, Reference).Tickets;

        Assert.Equal(["SUP-12", "SUP-15"], tickets.Select(t => t.Reference));
        Assert.True(tickets[0].Termine);
        Assert.Equal(Priorite.Basse, tickets[0].Priorite);
        Assert.Equal(Priorite.Haute, tickets[1].Priorite);
    }

    [Theory]
    [InlineData("Fermé", true)]
    [InlineData("Clos", true)]
    [InlineData("Closed", true)]
    [InlineData("Résolue", true)]
    [InlineData("Livré", true)]
    [InlineData("Annulé", true)]
    [InlineData("En attente", false)]
    [InlineData("", false)]
    public void Reconnait_les_statuts_termines(string statut, bool termine)
    {
        var tableau = T(["Numéro", "Sujet", "État"], ["1", "Demande", statut]);

        Assert.Equal(termine, Assert.Single(InterpretationTableau.Interpreter(tableau, Reference).Tickets).Termine);
    }

    [Fact]
    public void Signale_une_ligne_sans_reference_ou_sans_titre()
    {
        var tableau = T(["Référence", "Résumé"], ["", "Sans référence"], ["T-3", ""], ["T-4", "Valide"]);

        var resultat = InterpretationTableau.Interpreter(tableau, Reference);

        Assert.Equal("T-4", Assert.Single(resultat.Tickets).Reference);
        Assert.Equal(["Ligne 1 ignorée : référence absente.", "Ligne 2 ignorée : titre absent."], resultat.Avertissements);
    }

    [Fact]
    public void Prefere_les_lignes_budgetaires_quand_les_colonnes_de_chiffres_sont_presentes()
    {
        var tableau = T(["Lot", "Prévu", "Consommé"], ["Lot d'évolutions 12", "15", "9"]);

        Assert.Equal(GenreTableau.LignesBudgetaires, InterpretationTableau.Interpreter(tableau, Reference).Genre);
    }

    [Fact]
    public void Lit_le_module_du_ticket_quand_l_export_en_a_un()
    {
        var tableau = T(["Référence", "Titre", "Composant"], ["4512", "Export des engagements", "PIFI"], ["4513", "Droits des coordinations", ""]);

        var tickets = InterpretationTableau.Interpreter(tableau, Reference).Tickets;

        Assert.Equal("PIFI", tickets[0].Module);
        Assert.Null(tickets[1].Module);
    }

    [Fact]
    public void Reconnait_un_export_Jira_en_francais()
    {
        var tableau = T(["Type de ticket", "Clé de ticket", "Résumé", "Statut", "Priorité", "Composants", "Date d'échéance", "Créé"],
            ["Bug", "AIDP-512", "Export des engagements PIFI en erreur", "En cours", "Plus haute", "PIFI", "27/11/2026", "20/11/2026"],
            ["Tâche", "AIDP-518", "Filtre par bailleur", "Terminé(e)", "Moyenne", "AMS", "", "21/11/2026"],
            ["Tâche", "AIDP-520", "Abandonné", "Won't Do", "Plus basse", "", "", "22/11/2026"]);

        var resultat = InterpretationTableau.Interpreter(tableau, Reference);

        Assert.Equal(GenreTableau.Tickets, resultat.Genre);
        Assert.Equal(["AIDP-512", "AIDP-518", "AIDP-520"], resultat.Tickets.Select(t => t.Reference));
        Assert.Equal(Priorite.Haute, resultat.Tickets[0].Priorite);
        Assert.Equal("PIFI", resultat.Tickets[0].Module);
        Assert.Equal([false, true, true], resultat.Tickets.Select(t => t.Termine));
        Assert.Equal(Priorite.Basse, resultat.Tickets[2].Priorite);
    }

    [Fact]
    public void Lit_les_statuts_numerotes_du_workflow_AidImpact()
    {
        // Statuts relevés dans le Jira d'AidImpact : seul « 9- Terminé » est clos. « 6- Livré en preprod » et
        // « 8- Livré en prod » ne sont plus à faire : le client doit les valider (attente client, décision A40).
        var statuts = new[] { "1- A faire", "2- En cours de dev", "4- In Review", "6- Livré en preprod", "7- A livrer prod", "8- Livré en prod", "9- Terminé" };
        // Process d'évolutions : l'estimation transmise au client attend sa validation, les autres étapes sont du travail interne.
        Assert.All(new[] { "00- A Estimer", "01- Estimation en cours", "02- Estimation in review" }, st =>
            Assert.False(Assert.Single(InterpretationTableau.Interpreter(T(["Clé de ticket", "Résumé", "État"], ["X-1", "t", st]), Reference).Tickets).EnAttenteClient));
        Assert.True(Assert.Single(InterpretationTableau.Interpreter(T(["Clé de ticket", "Résumé", "État"], ["X-1", "t", "03- Estimation à valider client"]), Reference).Tickets).EnAttenteClient);
        var tableau = T(["Clé de ticket", "Résumé", "Statut", "Priorité"],
            statuts.Select((st, i) => new[] { $"SOL-{i}", "Ticket", st, "Medium" }).ToArray());

        var tickets = InterpretationTableau.Interpreter(tableau, Reference).Tickets;

        Assert.Equal([false, false, false, false, false, false, true], tickets.Select(t => t.Termine));
        Assert.Equal([false, false, false, true, false, true, false], tickets.Select(t => t.EnAttenteClient));
        Assert.All(tickets, t => Assert.Equal(Priorite.Normale, t.Priorite));
    }

    [Fact]
    public void Reconnait_un_export_Jira_en_anglais_avec_Component_s()
    {
        var tableau = T(["Issue Type", "Issue key", "Summary", "Status", "Priority", "Component/s", "Due Date"],
            ["Bug", "AIDP-601", "Contract amendment fails", "To Do", "Highest", "AMS", "2026-12-03"]);

        var ticket = Assert.Single(InterpretationTableau.Interpreter(tableau, Reference).Tickets);

        Assert.Equal("AIDP-601", ticket.Reference);
        Assert.Equal("AMS", ticket.Module);
        Assert.Equal(Priorite.Haute, ticket.Priorite);
        Assert.Equal(new DateOnly(2026, 12, 3), ticket.Echeance);
    }
}

/// <summary>
/// Export réel du Jira d'AidImpact (anonymisé ici) : 692 colonnes, plusieurs projets Jira dans un fichier,
/// dates « 25/sept./26 12:00 AM », statuts numérotés, module donné par les étiquettes (décisions A38 et A39).
/// </summary>
public class ExportJiraAidImpactTests
{
    private static readonly DateOnly Reference = new(2026, 12, 2);

    private static Tableau T(string[] colonnes, params string[][] lignes) =>
        new(colonnes, lignes.Select(l => (IReadOnlyList<string>)l).ToList());

    private static readonly string[] EnTetes =
        ["Résumé", "Clé de ticket", "Type de ticket", "État", "Clé de projet", "Nom du projet", "Priorité", "Date d'échéance", "Étiquettes", "Étiquettes", "Journal de travail", "Journal de travail"];

    [Fact]
    public void Lit_la_date_de_mise_a_jour_pour_dater_l_attente()
    {
        var tableau = T(["Clé de ticket", "Résumé", "État", "Mise à jour"], ["SOL-1", "Ticket", "6- Livré en preprod", "01/déc./26 1:18 PM"]);

        var ticket = Assert.Single(InterpretationTableau.Interpreter(tableau, Reference).Tickets);

        Assert.True(ticket.EnAttenteClient);
        Assert.Equal(new DateOnly(2026, 12, 1), ticket.MisAJourLe);
    }

    [Theory]
    [InlineData("25/sept./26 12:00 AM", 2026, 9, 25)]
    [InlineData("16/janv./26 12:00 AM", 2026, 1, 16)]
    [InlineData("03/févr./26 1:27 PM", 2026, 2, 3)]
    [InlineData("25/juin/25 12:00 AM", 2025, 6, 25)]
    [InlineData("15/oct./24 12:00 AM", 2024, 10, 15)]
    [InlineData("01/déc./26 1:27 PM", 2026, 12, 1)]
    [InlineData("14/juil./26 9:00 AM", 2026, 7, 14)]
    [InlineData("12/août/26 9:00 AM", 2026, 8, 12)]
    [InlineData("25/Sep/26 12:00 AM", 2026, 9, 25)]
    [InlineData("3 déc. 2026", 2026, 12, 3)]
    public void Lit_les_dates_abregees_de_Jira(string valeur, int annee, int mois, int jour)
    {
        var tableau = T(["Clé de ticket", "Résumé", "État", "Date d'échéance"], ["SOL-1", "Ticket", "1- A faire", valeur]);

        var ticket = Assert.Single(InterpretationTableau.Interpreter(tableau, Reference).Tickets);

        Assert.Equal(new DateOnly(annee, mois, jour), ticket.Echeance);
    }

    [Fact]
    public void Lit_le_projet_jira_les_etiquettes_et_ignore_les_colonnes_inutiles()
    {
        var tableau = T(EnTetes,
            ["PIFI - Ralentissements", "ACF-12", "Bug", "1- A faire", "ACF", "ACF", "Critique (SLA)", "", "PiFi_retours", "SpecOK", "", ""]);

        var resultat = InterpretationTableau.Interpreter(tableau, Reference);

        var ticket = Assert.Single(resultat.Tickets);
        Assert.Equal("ACF", ticket.CleProjet);
        Assert.Equal(Priorite.Haute, ticket.Priorite);
        Assert.Equal(["PiFi_retours", "SpecOK"], ticket.Etiquettes);
        Assert.DoesNotContain("Journal de travail", resultat.Resume);
    }

    [Fact]
    public void Reduit_un_export_aux_colonnes_utiles_sans_changer_le_resultat()
    {
        var tableau = T(EnTetes,
            ["Ticket A", "ACF-1", "Bug", "9- Terminé", "ACF", "ACF", "Medium", "25/sept./26 12:00 AM", "AMS_evolution", "", "w1", "w2"],
            ["Ticket B", "ACF-2", "Bug", "1- A faire", "ACF", "ACF", "High", "", "", "", "", ""]);

        var reduit = InterpretationTableau.ReduireAuxTickets(tableau);

        Assert.True(reduit.Colonnes.Count < tableau.Colonnes.Count);
        Assert.DoesNotContain("Journal de travail", reduit.Colonnes);
        Assert.Equal(InterpretationTableau.Interpreter(tableau, Reference).Tickets, InterpretationTableau.Interpreter(reduit, Reference).Tickets,
            new TicketsEgaux());
    }

    private sealed class TicketsEgaux : IEqualityComparer<TicketLu>
    {
        public bool Equals(TicketLu? x, TicketLu? y) =>
            x is not null && y is not null && x.Reference == y.Reference && x.Termine == y.Termine && x.Echeance == y.Echeance
            && x.Priorite == y.Priorite && x.CleProjet == y.CleProjet && (x.Etiquettes ?? []).SequenceEqual(y.Etiquettes ?? []);

        public int GetHashCode(TicketLu obj) => obj.Reference.GetHashCode(StringComparison.Ordinal);
    }

    [Fact]
    public void Ne_touche_pas_un_tableau_budgetaire()
    {
        var tableau = T(["Libellé", "Prévu", "Consommé"], ["Lot 1", "10", "4"]);

        Assert.Same(tableau, InterpretationTableau.ReduireAuxTickets(tableau));
    }

    private static TicketLu Tk(string reference, string titre, string? module = null, params string[] etiquettes) =>
        new(reference, titre, "1- A faire", Priorite.Normale, null, false, module, Etiquettes: etiquettes.Length == 0 ? null : etiquettes);

    [Fact]
    public void Deduit_le_module_d_un_ticket()
    {
        string[] modules = ["AMS", "PIFI"];

        Assert.Equal("PIFI", RoutageTickets.DeduireModule(Tk("A-1", "x", etiquettes: "PiFi_retours"), modules));
        Assert.Equal("AMS", RoutageTickets.DeduireModule(Tk("A-2", "x", etiquettes: ["SpecOK", "AMS_Sprint0"]), modules));
        Assert.Equal("PIFI", RoutageTickets.DeduireModule(Tk("A-3", "PIFI - Ralentissements importants"), modules));
        Assert.Equal("AMS", RoutageTickets.DeduireModule(Tk("A-4", "x", module: "ams"), modules));
        Assert.Null(RoutageTickets.DeduireModule(Tk("A-5", "Livraison DEV - 26/11"), modules));
        Assert.Null(RoutageTickets.DeduireModule(Tk("A-6", "x", etiquettes: ["AMS_a", "PIFI_b"]), modules)); // deux modules : rien n'est deviné
        Assert.Null(RoutageTickets.DeduireModule(Tk("A-7", "x", etiquettes: "AMS_a"), []));
    }

    private static (List<Projet>, Dictionary<Guid, Client>) Referentiel()
    {
        var clients = new[]
        {
            new Client { Nom = "Action contre la Faim" }, new Client { Nom = "Fondation Hans Wilsdorf" },
            new Client { Nom = "Reporters sans frontières" }, new Client { Nom = "Jakob und Emma Windler-Stiftung" },
            new Client { Nom = "Agronutrition" }, new Client { Nom = "GARDP" },
        };
        var projets = new List<Projet>();
        string[] noms = ["ACF", "FHW", "RSF", "Windler", "Agronutrition", "GARDP"];
        for (var i = 0; i < noms.Length; i++)
        {
            projets.Add(new Projet { Nom = noms[i], ClientId = clients[i].Id });
        }

        return (projets, clients.ToDictionary(c => c.Id));
    }

    private static TicketLu Jira(string cle, string nom) =>
        new($"{cle}-1", "Ticket", "1- A faire", Priorite.Normale, null, false, CleProjet: cle, NomProjet: nom);

    [Fact]
    public void Repartit_les_projets_jira_dans_les_projets_cockpit()
    {
        var (projets, clients) = Referentiel();
        TicketLu[] tickets =
        [
            Jira("ACF", "ACF"), Jira("RSF", "Reporters Sans Frontières"), Jira("FHW", "Fondation Hans Wilsdorf"),
            Jira("FHWW", "Fondation Hans Wilsdorf - WEB"), Jira("GAR", "GARDP"), Jira("WIN", "Fondation Windler"),
            Jira("AGRN", "AGRO"), Jira("FAGI", "FAGI"),
        ];

        var groupes = RoutageTickets.Router(tickets, projets, clients, null).ToDictionary(g => g.CleExterne!);

        Assert.Equal("ACF", groupes["ACF"].Projet?.Nom);
        Assert.Equal("RSF", groupes["RSF"].Projet?.Nom);
        Assert.Equal("FHW", groupes["FHW"].Projet?.Nom);
        Assert.Equal("FHW", groupes["FHWW"].Projet?.Nom);
        Assert.Equal("GARDP", groupes["GAR"].Projet?.Nom);
        Assert.Equal("Windler", groupes["WIN"].Projet?.Nom);
        Assert.Equal("Agronutrition", groupes["AGRN"].Projet?.Nom);
        Assert.Null(groupes["FAGI"].Projet);
        Assert.Contains("aucun projet", groupes["FAGI"].Raison, StringComparison.Ordinal);
    }

    [Fact]
    public void Un_mot_cle_du_projet_cockpit_l_emporte()
    {
        var (projets, clients) = Referentiel();
        var gardp = projets.Single(p => p.Nom == "GARDP");
        projets[projets.IndexOf(gardp)] = gardp with { MotsCles = ["FAGI"] };

        var groupes = RoutageTickets.Router([Jira("FAGI", "FAGI"), Jira("ACF", "ACF")], projets, clients, null);

        Assert.Equal("GARDP", groupes.Single(g => g.CleExterne == "FAGI").Projet?.Nom);
    }

    [Fact]
    public void Ne_choisit_pas_entre_deux_projets_possibles()
    {
        var (projets, clients) = Referentiel();
        var doublon = projets[0] with { Id = Guid.NewGuid(), Nom = "ACF bis" };
        projets.Add(doublon);
        projets[0] = projets[0] with { MotsCles = ["XYZ"] };
        projets[^1] = doublon with { MotsCles = ["XYZ"] };

        var groupe = RoutageTickets.Router([Jira("XYZ", "XYZ"), Jira("RSF", "RSF")], projets, clients, null).Single(g => g.CleExterne == "XYZ");

        Assert.Null(groupe.Projet);
        Assert.Contains("plusieurs projets", groupe.Raison, StringComparison.Ordinal);
    }

    [Fact]
    public void Un_seul_projet_jira_va_dans_le_projet_choisi()
    {
        var (projets, clients) = Referentiel();
        var choisi = projets.Single(p => p.Nom == "RSF");

        var groupes = RoutageTickets.Router([Jira("ZZZ", "Inconnu"), Jira("ZZZ", "Inconnu")], projets, clients, choisi);

        Assert.Equal(choisi.Id, Assert.Single(groupes).Projet?.Id);
    }
}
