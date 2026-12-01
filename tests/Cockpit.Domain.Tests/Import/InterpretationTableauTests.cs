using Cockpit.Domain.Import;

namespace Cockpit.Domain.Tests.Import;

/// <summary>Budgets et plannings importés en .csv ou .xlsx : lignes budgétaires, jalons (CDC §3, §4).</summary>
public class InterpretationTableauTests
{
    private static readonly DateOnly Reference = new(2026, 12, 1);

    private static Tableau T(string[] colonnes, params string[][] lignes) =>
        new(colonnes, lignes.Select(l => (IReadOnlyList<string>)l).ToList());

    [Fact]
    public void Reconnait_des_lignes_budgetaires_en_jours()
    {
        var tableau = T(["Ligne budgétaire", "Prévu (j)", "Consommé", "Reste à faire"],
            ["Spécifications", "42", "44", "5"],
            ["Pilotage et recette", "36", "37,5", "4"],
            ["", "", "", ""]);

        var resultat = InterpretationTableau.Interpreter(tableau, Reference);

        Assert.Equal(GenreTableau.LignesBudgetaires, resultat.Genre);
        Assert.Equal(2, resultat.LignesBudgetaires.Count);
        Assert.Equal(new LigneBudgetaireLue("Pilotage et recette", 36m, 37.5m, 4m), resultat.LignesBudgetaires[1]);
        Assert.Equal("2 lignes budgétaires repérées (colonnes : Ligne budgétaire, Prévu (j), Consommé, Reste à faire).", resultat.Resume);
    }

    [Fact]
    public void Reconnait_des_jalons()
    {
        var tableau = T(["Jalon", "Date"], ["Comité de pilotage", "10/12/2026"], ["Livraison lot 1", "2027-01-07"]);

        var resultat = InterpretationTableau.Interpreter(tableau, Reference);

        Assert.Equal(GenreTableau.Jalons, resultat.Genre);
        Assert.Equal([new JalonLu("Comité de pilotage", new DateOnly(2026, 12, 10)), new JalonLu("Livraison lot 1", new DateOnly(2027, 1, 7))], resultat.Jalons);
    }

    [Fact]
    public void Signale_les_lignes_illisibles_sans_les_inventer()
    {
        var tableau = T(["Poste", "Budget", "Réalisé"], ["Recette", "douze", "3"], ["Support", "10", "2"]);

        var resultat = InterpretationTableau.Interpreter(tableau, Reference);

        var ligne = Assert.Single(resultat.LignesBudgetaires);
        Assert.Equal("Support", ligne.Libelle);
        Assert.Equal(["Ligne 1 ignorée : « douze » n'est pas un nombre."], resultat.Avertissements);
    }

    [Fact]
    public void Laisse_l_utilisateur_choisir_quand_les_colonnes_ne_sont_pas_reconnues()
    {
        var tableau = T(["Nom", "Adresse", "Ville"], ["Bâtir Sud", "12 rue Haute", "Albi"]);

        var resultat = InterpretationTableau.Interpreter(tableau, Reference);

        Assert.Equal(GenreTableau.NonReconnu, resultat.Genre);
        Assert.Equal("Colonnes non reconnues (Nom, Adresse, Ville) : choisir à quoi correspond ce fichier.", resultat.Resume);
    }
}
