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
        Assert.Equal("3 tickets repérés, dont 2 ouverts (colonnes : ID, Titre, Statut, Priorité, Date d'échéance).", resultat.Resume);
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
        // Statuts relevés dans le Jira d'AidImpact : seul « 9- Terminé » est clos pour Jira,
        // mais « 8- Livré en prod » ne demande plus rien au chef de projet ; « 6- Livré en preprod » reste à valider.
        var statuts = new[] { "1- A faire", "2- En cours de dev", "4- In Review", "6- Livré en preprod", "7- A livrer prod", "8- Livré en prod", "9- Terminé" };
        var tableau = T(["Clé de ticket", "Résumé", "Statut", "Priorité"],
            statuts.Select((st, i) => new[] { $"SOL-{i}", "Ticket", st, "Medium" }).ToArray());

        var tickets = InterpretationTableau.Interpreter(tableau, Reference).Tickets;

        Assert.Equal([false, false, false, false, false, true, true], tickets.Select(t => t.Termine));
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
